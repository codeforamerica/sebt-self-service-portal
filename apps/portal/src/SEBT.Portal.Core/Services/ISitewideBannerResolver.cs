namespace SEBT.Portal.Core.Services;

/// <summary>
/// A surface that can show a sitewide banner.
/// </summary>
public enum SitewideBannerSurface
{
    Portal,
    EnrollmentChecker
}

/// <summary>
/// What a surface should show for its sitewide banner.
/// </summary>
/// <param name="Enabled">True when the banner should be shown.</param>
/// <param name="Message">Per-language copy keyed by lowercase ISO code; blank entries are removed.</param>
/// <param name="Type">One of info, success, warning, error.</param>
/// <param name="Dismissible">True when visitors can dismiss the banner.</param>
/// <param name="Pages">App-relative paths the banner is limited to, trimmed with blanks removed; empty means every page.</param>
public sealed record SitewideBannerState(
    bool Enabled,
    IReadOnlyDictionary<string, string> Message,
    string Type,
    bool Dismissible,
    IReadOnlyList<string> Pages);

/// <summary>
/// Resolves the sitewide banner for a surface from its feature flag and the hot-reloaded
/// <c>SitewideBanner</c> configuration. Never throws: a bad configuration value yields a disabled banner.
/// </summary>
public interface ISitewideBannerResolver
{
    /// <summary>
    /// Resolves the banner state for <paramref name="surface"/>.
    /// </summary>
    Task<SitewideBannerState> ResolveAsync(SitewideBannerSurface surface);
}
