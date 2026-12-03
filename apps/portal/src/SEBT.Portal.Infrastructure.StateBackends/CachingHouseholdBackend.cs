using System.Text.Json;
using Microsoft.Extensions.Caching.Hybrid;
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

    private readonly ConfigurableStateBackend _inner;
    private readonly HybridCache _cache;
    private readonly IIdentifierHasher _hasher;
    private readonly StateBackendCacheSettings _settings;
    private readonly HybridCacheEntryOptions _foundOptions;
    private readonly HybridCacheEntryOptions _notFoundOptions;

    /// <summary>Creates the caching wrapper around the configurable backend.</summary>
    public CachingHouseholdBackend(
        ConfigurableStateBackend inner,
        HybridCache cache,
        IIdentifierHasher hasher,
        StateBackendCacheSettings settings)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(hasher);
        ArgumentNullException.ThrowIfNull(settings);

        _inner = inner;
        _cache = cache;
        _hasher = hasher;
        _settings = settings;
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

        string responseJson = await _cache.GetOrCreateAsync(
            key,
            fetch,
            static (state, ct) => state.FetchAsync(ct),
            _foundOptions,
            tags,
            cancellationToken).ConfigureAwait(false);

        HouseholdLookupResult result = _inner.MapHouseholdResponseJson(responseJson);

        // GetOrCreateAsync uses one TTL for every result. Shorten not-found entries, but only on the
        // fetch that created them so repeat hits don't extend the TTL.
        if (fetch.Fetched && result.Status == HouseholdLookupStatus.NotFound)
        {
            if (_settings.NegativeCacheSeconds == 0)
            {
                await _cache.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _cache.SetAsync(key, responseJson, _notFoundOptions, tags, cancellationToken)
                    .ConfigureAwait(false);
            }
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

    // Runs after failed writes too, since the backend may have applied them. Ignores cancellation
    // so an aborted request still clears the entry.
    private async Task InvalidateAsync(string? householdIdentifier)
    {
        if (string.IsNullOrWhiteSpace(householdIdentifier))
        {
            return;
        }

        await _cache.RemoveByTagAsync(TagFor(householdIdentifier), CancellationToken.None).ConfigureAwait(false);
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
