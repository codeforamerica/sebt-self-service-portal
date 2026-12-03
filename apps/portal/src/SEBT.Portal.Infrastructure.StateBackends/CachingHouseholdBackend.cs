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

    private static readonly HybridCacheEntryOptions ReadOnlyOptions = new()
    {
        Flags = HybridCacheEntryFlags.DisableLocalCacheWrite | HybridCacheEntryFlags.DisableDistributedCacheWrite,
    };

    private readonly ConfigurableStateBackend _inner;
    private readonly HybridCache _cache;
    private readonly IIdentifierHasher _hasher;
    private readonly StateBackendCacheSettings _settings;
    private readonly ILogger<CachingHouseholdBackend> _logger;
    private readonly HybridCacheEntryOptions _foundOptions;
    private readonly HybridCacheEntryOptions _notFoundOptions;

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
        string[] tags = [TagFor(request.HouseholdIdentifier)];
        var fetch = new LookupFetch(_inner, request);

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

        if (fetch.Fetched)
        {
            await TryStoreAsync(key, responseJson, tags, result.Status).ConfigureAwait(false);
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

    // A cache failure is logged and swallowed so it never replaces the lookup result.
    private async Task TryStoreAsync(
        string key, string responseJson, string[] tags, HouseholdLookupStatus status)
    {
        bool found = status == HouseholdLookupStatus.Found;
        if (!found && _settings.NegativeCacheSeconds == 0)
        {
            return;
        }

        try
        {
            await _cache.SetAsync(
                key, responseJson, found ? _foundOptions : _notFoundOptions, tags, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to cache a household lookup; the next lookup will call the state backend.");
        }
    }

    // Runs after failed writes too, since the backend may have applied them. Ignores cancellation,
    // and logs cache failures instead of throwing so the write's own result reaches the caller.
    private async Task InvalidateAsync(string? householdIdentifier)
    {
        if (string.IsNullOrWhiteSpace(householdIdentifier))
        {
            return;
        }

        try
        {
            await _cache.RemoveByTagAsync(TagFor(householdIdentifier), CancellationToken.None).ConfigureAwait(false);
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
    private string TagFor(string householdIdentifier) =>
        TagPrefix + _hasher.Hash(householdIdentifier.ToLowerInvariant());

    private sealed class LookupFetch(ConfigurableStateBackend backend, HouseholdLookupRequest request)
    {
        public bool Fetched { get; private set; }

        public async ValueTask<string> FetchAsync(CancellationToken cancellationToken)
        {
            string responseJson = await backend.FetchHouseholdResponseJsonAsync(request, cancellationToken)
                .ConfigureAwait(false);
            Fetched = true;
            return responseJson;
        }
    }
}
