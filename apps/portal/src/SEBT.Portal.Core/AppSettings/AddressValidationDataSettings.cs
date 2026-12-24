using System.ComponentModel.DataAnnotations;

namespace SEBT.Portal.Core.AppSettings;

/// <summary>
/// Per-state address validation data loaded from <c>appsettings.{state}.json</c>.
/// Contains blocked address lists, street abbreviation mappings, and length constraints
/// that vary by state. Empty defaults allow states without these constraints to run
/// without additional configuration.
/// </summary>
public sealed class AddressValidationDataSettings : IHaveConfigSectionName
{
    public static string SectionName => "AddressValidationData";

    /// <summary>
    /// Addresses where the state cannot deliver mail (e.g., government office buildings
    /// used as default addresses). Matched after street type normalization, so both
    /// "645 H St NE" and "645 H Street NE" will match.
    /// </summary>
    public string[] BlockedAddresses { get; set; } = [];

    /// <summary>
    /// File name of a blocked-address CSV embedded in the Infrastructure assembly from its
    /// <c>BlockedAddresses</c> folder (e.g. <c>co-undeliverable-addresses.csv</c>). Leave unset
    /// when the state has no such file. A name that matches no embedded file fails startup.
    /// Ignored when <see cref="BlockedAddressFilePath"/> is set.
    /// </summary>
    public string? BlockedAddressFile { get; set; }

    /// <summary>
    /// Path to a blocked-address CSV on disk, absolute or relative to the content root
    /// (e.g. <c>state-assets/co/blocked-addresses.csv</c>). A path with no file fails startup.
    /// </summary>
    public string? BlockedAddressFilePath { get; set; }

    /// <summary>
    /// Maps long street names to abbreviated forms for addresses that exceed
    /// <see cref="MaxStreetAddressLength"/>. When a match is found and the abbreviated
    /// result fits within the limit, the service returns a suggestion instead of rejecting.
    /// </summary>
    public Dictionary<string, string> StreetAbbreviations { get; set; } = new();

    /// <summary>
    /// Maximum allowed length for street address line 1, enforced by the card vendor.
    /// Set to 0 to disable the length check (default). When set, addresses exceeding
    /// this limit trigger abbreviation lookup or rejection.
    /// </summary>
    [Range(0, int.MaxValue, ErrorMessage = "AddressValidationData:MaxStreetAddressLength must not be negative; use 0 to disable the length check.")]
    public int MaxStreetAddressLength { get; set; }
}
