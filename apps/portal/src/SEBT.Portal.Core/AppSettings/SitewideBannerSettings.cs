namespace SEBT.Portal.Core.AppSettings;

/// <summary>
/// Copy and styling for the sitewide banner on each surface. The on/off toggles are the
/// <see cref="FeatureFlags.EnablePortalSitewideBanner"/> and
/// <see cref="FeatureFlags.EnableCheckerSitewideBanner"/> feature flags.
///
/// Deliberately its own section with no validator: it hot-reloads from AWS AppConfig, and a bad
/// banner value must never fail <see cref="EnrollmentCheckerSettings"/> consumers. Read it via
/// <c>IOptionsMonitor&lt;T&gt;</c> so reloads take effect without a restart.
/// </summary>
public class SitewideBannerSettings : IHaveConfigSectionName
{
    public static string SectionName => "SitewideBanner";

    /// <summary>
    /// Banner shown on the self-service portal.
    /// </summary>
    public SitewideBannerSurfaceSettings Portal { get; set; } = new();

    /// <summary>
    /// Banner shown on the standalone enrollment checker.
    /// </summary>
    public SitewideBannerSurfaceSettings EnrollmentChecker { get; set; } = new();
}

/// <summary>
/// Banner copy and type for one surface.
/// </summary>
public class SitewideBannerSurfaceSettings
{
    /// <summary>
    /// Per-language banner copy, keyed by lowercase ISO language code (e.g. "en", "es").
    /// Language selection and fallback happen client-side.
    /// </summary>
    public Dictionary<string, string> Message { get; set; } = new();

    /// <summary>
    /// Banner severity: info, success, warning, or error. Anything else is served as info.
    /// </summary>
    public string? Type { get; set; }
}
