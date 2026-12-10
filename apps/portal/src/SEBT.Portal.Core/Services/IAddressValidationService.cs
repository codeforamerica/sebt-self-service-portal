using SEBT.Portal.Core.Models.Household;

namespace SEBT.Portal.Core.Services;

/// <summary>
/// Legacy façade over <see cref="IAddressVerificationService"/> for simple valid/invalid checks.
/// Prefer <see cref="IAddressVerificationService"/> for structured errors, identifiers, and metadata.
/// </summary>
public interface IAddressValidationService
{
    /// <summary>
    /// Validates the given address and returns a result indicating whether the address is valid,
    /// invalid, or has a suggested alternative.
    /// </summary>
    Task<AddressValidationResult> ValidateAsync(Address address, CancellationToken cancellationToken = default);
}

/// <summary>
/// Result of an address validation call.
/// </summary>
/// <param name="IsValid">Whether the address passed validation.</param>
/// <param name="NormalizedAddress">USPS-normalized address when valid, if available.</param>
/// <param name="SuggestedAddress">An alternative address suggested by the validation service, if any.</param>
/// <param name="ErrorMessage">A user-facing error message if validation failed.</param>
/// <param name="Reason">The specific reason for the validation outcome (e.g., "blocked", "too_long", "abbreviated").</param>
/// <param name="MaxStreetAddressLength">The state's street length limit, set only when that limit produced the outcome ("too_long", "abbreviated").</param>
public record AddressValidationResult(
    bool IsValid,
    Address? NormalizedAddress = null,
    Address? SuggestedAddress = null,
    string? ErrorMessage = null,
    string? Reason = null,
    int? MaxStreetAddressLength = null)
{
    public static AddressValidationResult Valid(Address? normalizedAddress = null) =>
        new(true, NormalizedAddress: normalizedAddress);

    public static AddressValidationResult Invalid(string errorMessage, string reason, int? maxStreetAddressLength = null) =>
        new(false, ErrorMessage: errorMessage, Reason: reason, MaxStreetAddressLength: maxStreetAddressLength);

    public static AddressValidationResult Suggestion(Address suggested, string reason, int? maxStreetAddressLength = null) =>
        new(false, SuggestedAddress: suggested, Reason: reason, MaxStreetAddressLength: maxStreetAddressLength);
}
