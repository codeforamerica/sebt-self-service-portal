namespace SEBT.Portal.Infrastructure.StateBackends;

/// <summary>
/// Household lookup caching for the configurable state backend, bound from <c>StateBackend:Cache</c>.
/// </summary>
public sealed class StateBackendCacheSettings
{
    /// <summary>Set these as <c>StateBackend__Cache__*</c> environment variables to override appsettings.</summary>
    public const string SectionName = "StateBackend:Cache";

    /// <summary>Whether household lookups are cached.</summary>
    public bool Enabled { get; set; }

    /// <summary>How long a found household stays cached.</summary>
    public int TtlMinutes { get; set; } = 15;

    /// <summary>How long a not-found result stays cached.</summary>
    public int NegativeCacheSeconds { get; set; } = 60;

    /// <summary>
    /// In-process (L1) TTL. Requests aren't pinned to one pod, so a short value limits how long a pod
    /// keeps serving an entry that another pod has invalidated.
    /// </summary>
    public int LocalCacheExpirationSeconds { get; set; } = 1;

    /// <summary>Returns one message per invalid setting; empty when the settings are valid.</summary>
    public IEnumerable<string> Validate()
    {
        if (TtlMinutes <= 0)
        {
            yield return $"{SectionName}:TtlMinutes must be greater than 0 (got {TtlMinutes}).";
        }

        if (NegativeCacheSeconds < 0)
        {
            yield return $"{SectionName}:NegativeCacheSeconds must be 0 or greater (got {NegativeCacheSeconds}).";
        }

        if (LocalCacheExpirationSeconds <= 0)
        {
            yield return $"{SectionName}:LocalCacheExpirationSeconds must be greater than 0 (got {LocalCacheExpirationSeconds}).";
        }
    }
}
