using SEBT.Portal.Core.Services;

namespace SEBT.Portal.Api.Models;

/// <summary>
/// Sitewide banner state for one surface. Served unauthenticated so clients can poll it.
/// </summary>
public class SitewideBannerResponse
{
    /// <summary>
    /// Whether the banner should be shown.
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// Per-language banner copy, keyed by lowercase ISO language code (e.g. "en", "es").
    /// The client picks the active language.
    /// </summary>
    public Dictionary<string, string> Message { get; init; } = new();

    /// <summary>
    /// Banner severity: info, success, warning, or error.
    /// </summary>
    public string Type { get; init; } = "info";

    /// <summary>
    /// Whether visitors can dismiss the banner.
    /// </summary>
    public bool Dismissible { get; init; }

    /// <summary>
    /// App-relative paths the banner is limited to. Empty means every page; the client normalizes and matches them.
    /// </summary>
    public List<string> Pages { get; init; } = new();

    /// <summary>
    /// Maps a resolved banner state to its response shape.
    /// </summary>
    public static SitewideBannerResponse From(SitewideBannerState state) => new()
    {
        Enabled = state.Enabled,
        Message = new Dictionary<string, string>(state.Message),
        Type = state.Type,
        Dismissible = state.Dismissible,
        Pages = state.Pages.ToList()
    };
}
