using System.Text.Json;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging;
using SEBT.Portal.Core.Services;
using SEBT.Portal.Core.StateBackends;

namespace SEBT.Portal.Infrastructure.StateBackends;

/// <summary>
/// Caches household lookups from <see cref="ConfigurableStateBackend"/> and clears a household's
/// cached lookups whenever a write is attempted for it.
/// </summary>
public sealed class CachingHouseholdBackend :
    IHouseholdLookupBackend,
    ICardReplacementBackend,
    IAddressUpdateBackend
{
    private const string KeyPrefix = "state-backend:household:";
    private const string TagPrefix = "state-backend:household-id:";
    private const string WriteMarkerPrefix = "state-backend:household-write:";
    private const string NoWriteMarker = "";

    private static readonly HybridCacheEntryOptions ReadOnlyOptions = new()
    {
        Flags = HybridCacheEntryFlags.DisableLocalCacheWrite | HybridCacheEntryFlags.DisableDistributedCacheWrite,
    };

    // Markers skip the in-process cache so every pod sees another pod's write immediately.
    private static readonly HybridCacheEntryOptions WriteMarkerReadOptions = new()
    {
        Flags = HybridCacheEntryFlags.DisableLocalCache | HybridCacheEntryFlags.DisableDistributedCacheWrite,
    };

    private readonly ConfigurableStateBackend _inner;
    private readonly HybridCache _cache;
    private readonly IIdentifierHasher _hasher;
    private readonly StateBackendCacheSettings _settings;
    private readonly ILogger<CachingHouseholdBackend> _logger;
    private readonly HybridCacheEntryOptions _foundOptions;
    private readonly HybridCacheEntryOptions _notFoundOptions;
    private readonly HybridCacheEntryOptions _writeMarkerOptions;

    /// <summary>Creates the caching wrapper around the configurable backend.</summary>
    public CachingHouseholdBackend(
        ConfigurableStateBackend inner,
        HybridCache cache,
        IIdentifierHasher hasher,
        StateBackendCacheSettings settings,
        ILogger<CachingHouseholdBackend> logger)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(hasher);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(logger);

        _inner = inner;
        _cache = cache;
        _hasher = hasher;
        _settings = settings;
        _logger = logger;
        _foundOptions = new HybridCacheEntryOptions
        {
            Expiration = TimeSpan.FromMinutes(settings.TtlMinutes),
            LocalCacheExpiration = TimeSpan.FromSeconds(settings.LocalCacheExpirationSeconds),
        };
        _notFoundOptions = new HybridCacheEntryOptions
        {
            Expiration = TimeSpan.FromSeconds(settings.NegativeCacheSeconds),
            LocalCacheExpiration = TimeSpan.FromSeconds(settings.NegativeCacheSeconds),
        };
        _writeMarkerOptions = new HybridCacheEntryOptions
        {
            Expiration = TimeSpan.FromMinutes(settings.TtlMinutes),
            Flags = HybridCacheEntryFlags.DisableLocalCache,
        };
    }

    /// <inheritdoc />
    public async Task<HouseholdLookupResult> LookupHouseholdAsync(
        HouseholdLookupRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Writes invalidate by household identifier, so lookups without one (IC+DOB matches) skip the cache.
        if (string.IsNullOrWhiteSpace(request.HouseholdIdentifier))
        {
            return await _inner.LookupHouseholdAsync(request, cancellationToken).ConfigureAwait(false);
        }

        string key = KeyFor(request);
        string? householdHash = HouseholdHash(request.HouseholdIdentifier);
        string[] tags = [TagPrefix + householdHash];
        var fetch = new LookupFetch(this, request, WriteMarkerPrefix + householdHash);

        // GetOrCreateAsync can't vary the TTL by result, so it only reads here; a fresh fetch is
        // stored below once we know whether it found a household.
        string responseJson = await _cache.GetOrCreateAsync(
            key,
            fetch,
            static (state, ct) => state.FetchAsync(ct),
            ReadOnlyOptions,
            tags,
            cancellationToken).ConfigureAwait(false);

        HouseholdLookupResult result = _inner.MapHouseholdResponseJson(responseJson);

        if (fetch.Fetched && await TryStoreAsync(key, responseJson, tags, result.Status).ConfigureAwait(false))
        {
            await DiscardIfWrittenDuringFetchAsync(key, fetch).ConfigureAwait(false);
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<WriteResult> RequestCardReplacementAsync(
        CardReplacementRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            return await _inner.RequestCardReplacementAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await InvalidateAsync(request.HouseholdIdentifier).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<WriteResult> UpdateAddressAsync(
        AddressUpdateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            return await _inner.UpdateAddressAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await InvalidateAsync(request.HouseholdIdentifier).ConfigureAwait(false);
        }
    }

    private async Task<bool> TryStoreAsync(
        string key, string responseJson, string[] tags, HouseholdLookupStatus status)
    {
        bool found = status == HouseholdLookupStatus.Found;
        if (!found && _settings.NegativeCacheSeconds == 0)
        {
            return false;
        }

        try
        {
            await _cache.SetAsync(
                key, responseJson, found ? _foundOptions : _notFoundOptions, tags, CancellationToken.None)
                .ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to cache a household lookup; the next lookup will call the state backend.");
            return false;
        }
    }

    // A write that lands while the backend call is in flight clears the tag before this entry
    // exists, so the changed write marker is the only sign the stored response may predate it.
    private async Task DiscardIfWrittenDuringFetchAsync(string key, LookupFetch fetch)
    {
        string markerAfterStore = await ReadWriteMarkerAsync(fetch.WriteMarkerKey).ConfigureAwait(false);
        if (markerAfterStore == fetch.WriteMarkerBeforeFetch)
        {
            return;
        }

        try
        {
            await _cache.RemoveAsync(key, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to discard a household lookup that overlapped a write; it may be stale for up to {TtlMinutes} minutes.",
                _settings.TtlMinutes);
        }
    }

    private async Task<string> ReadWriteMarkerAsync(string markerKey) =>
        await _cache.GetOrCreateAsync(
            markerKey,
            static _ => ValueTask.FromResult(NoWriteMarker),
            WriteMarkerReadOptions,
            cancellationToken: CancellationToken.None).ConfigureAwait(false);

    // Runs after failed writes too, since the backend may have applied them, and never throws.
    // The marker must change before the tag is cleared; see DiscardIfWrittenDuringFetchAsync.
    private async Task InvalidateAsync(string? householdIdentifier)
    {
        if (string.IsNullOrWhiteSpace(householdIdentifier))
        {
            return;
        }

        string? householdHash = HouseholdHash(householdIdentifier);
        try
        {
            await _cache.SetAsync(
                WriteMarkerPrefix + householdHash,
                Guid.NewGuid().ToString("N"),
                _writeMarkerOptions,
                cancellationToken: CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to record a household write; a lookup running during it may stay cached for up to {TtlMinutes} minutes.",
                _settings.TtlMinutes);
        }

        try
        {
            await _cache.RemoveByTagAsync(TagPrefix + householdHash, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to invalidate cached household lookups after a write; they may be stale for up to {TtlMinutes} minutes.",
                _settings.TtlMinutes);
        }
    }

    // Uses HashExact because Hash strips dashes, which would give a-b@x.test and ab@x.test the same key.
    private string KeyFor(HouseholdLookupRequest request)
    {
        var canonical = new
        {
            signals = request.Signals
                .OrderBy(s => s.Type, StringComparer.Ordinal)
                .ThenBy(s => s.Value, StringComparer.Ordinal)
                .Select(s => new[] { s.Type, s.Value }),
            proofed = request.IsProofed,
            portalUuid = request.PortalUuid,
        };

        return KeyPrefix + _hasher.HashExact(JsonSerializer.Serialize(canonical));
    }

    // Normalized so reads and writes match even if they format the identifier differently.
    // A collision here only clears an extra entry.
    private string? HouseholdHash(string householdIdentifier) =>
        _hasher.Hash(householdIdentifier.ToLowerInvariant());

    private sealed class LookupFetch(
        CachingHouseholdBackend owner, HouseholdLookupRequest request, string writeMarkerKey)
    {
        public string WriteMarkerKey { get; } = writeMarkerKey;

        public string WriteMarkerBeforeFetch { get; private set; } = NoWriteMarker;

        public bool Fetched { get; private set; }

        public async ValueTask<string> FetchAsync(CancellationToken cancellationToken)
        {
            WriteMarkerBeforeFetch = await owner.ReadWriteMarkerAsync(WriteMarkerKey).ConfigureAwait(false);
            string responseJson = await owner._inner.FetchHouseholdResponseJsonAsync(request, cancellationToken)
                .ConfigureAwait(false);
            Fetched = true;
            return responseJson;
        }
    }
}
