using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.FeatureManagement;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Services;

namespace SEBT.Portal.Infrastructure.Services;

/// <summary>
/// Default <see cref="ISitewideBannerResolver"/>: the surface's feature flag toggles the banner and the
/// <c>SitewideBanner</c> section supplies copy and type.
/// </summary>
public sealed class SitewideBannerResolver : ISitewideBannerResolver
{
    private const string DefaultType = "info";
    private static readonly HashSet<string> ValidTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "info", "success", "warning", "error"
    };

    private readonly IFeatureManager _featureManager;
    private readonly IOptionsMonitor<SitewideBannerSettings> _settings;
    private readonly ILogger<SitewideBannerResolver> _logger;

    /// <summary>
    /// Creates a resolver that reads each surface's flag and its hot-reloaded banner settings.
    /// </summary>
    public SitewideBannerResolver(
        IFeatureManager featureManager,
        IOptionsMonitor<SitewideBannerSettings> settings,
        ILogger<SitewideBannerResolver> logger)
    {
        _featureManager = featureManager;
        _settings = settings;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<SitewideBannerState> ResolveAsync(SitewideBannerSurface surface)
    {
        var flagName = surface switch
        {
            SitewideBannerSurface.Portal => FeatureFlags.EnablePortalSitewideBanner,
            SitewideBannerSurface.EnrollmentChecker => FeatureFlags.EnableCheckerSitewideBanner,
            _ => throw new ArgumentOutOfRangeException(nameof(surface), surface, null)
        };

        SitewideBannerSurfaceSettings surfaceSettings;
        try
        {
            // CurrentValue (not a snapshot) so AWS AppConfig hot-reloads apply. It throws when the
            // binder rejects a pushed value, which must not take the features endpoints down.
            var settings = _settings.CurrentValue;
            surfaceSettings = surface == SitewideBannerSurface.Portal ? settings.Portal : settings.EnrollmentChecker;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Sitewide banner configuration for {Surface} could not be read; serving it disabled", surface);
            return new SitewideBannerState(false, new Dictionary<string, string>(), DefaultType, false, Array.Empty<string>());
        }

        var enabled = await _featureManager.IsEnabledAsync(flagName);
        var message = (surfaceSettings.Message ?? new Dictionary<string, string>())
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Value))
            .ToDictionary(entry => entry.Key, entry => entry.Value);

        var pages = (surfaceSettings.Pages ?? new List<string>())
            .Where(page => !string.IsNullOrWhiteSpace(page))
            .Select(page => page.Trim())
            .ToList();

        return new SitewideBannerState(
            enabled,
            message,
            ResolveType(surface, surfaceSettings.Type),
            ResolveDismissible(surface, surfaceSettings.Dismissible),
            pages);
    }

    private bool ResolveDismissible(SitewideBannerSurface surface, string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return false;
        }

        if (bool.TryParse(configured.Trim(), out var dismissible))
        {
            return dismissible;
        }

        _logger.LogWarning(
            "Sitewide banner dismissible value {Dismissible} for {Surface} is not true or false; serving it not dismissible",
            configured,
            surface);
        return false;
    }

    private string ResolveType(SitewideBannerSurface surface, string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return DefaultType;
        }

        if (ValidTypes.Contains(configured.Trim()))
        {
            return configured.Trim().ToLowerInvariant();
        }

        _logger.LogWarning(
            "Sitewide banner type {Type} for {Surface} is not one of info, success, warning, error; serving info",
            configured,
            surface);
        return DefaultType;
    }
}
