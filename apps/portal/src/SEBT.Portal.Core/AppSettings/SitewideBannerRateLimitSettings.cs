using System.ComponentModel.DataAnnotations;

namespace SEBT.Portal.Core.AppSettings;

/// <summary>
/// Configuration settings for rate limiting the public portal sitewide banner endpoint.
/// Its own policy so every open portal tab polling the banner cannot drain the budget of
/// other public endpoints behind a shared NAT.
/// </summary>
public class SitewideBannerRateLimitSettings : IHaveConfigSectionName
{
    public static string SectionName => "SitewideBannerRateLimitSettings";

    /// <summary>
    /// Maximum number of banner requests allowed per window per IP address.
    /// A 429 only delays banner pickup by a poll cycle.
    /// </summary>
    [Range(1, 1000, ErrorMessage = "PermitLimit must be between 1 and 1000.")]
    public int PermitLimit { get; set; } = 30;

    /// <summary>
    /// Time window for rate limiting in minutes.
    /// </summary>
    [Range(0.1, 60.0, ErrorMessage = "WindowMinutes must be between 0.1 and 60.")]
    public double WindowMinutes { get; set; } = 1.0;
}
