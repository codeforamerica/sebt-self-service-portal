namespace SEBT.Portal.Core.Models.EnrollmentCheck;

public class DeidentifiedChildResult
{
    public int BirthYear { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? EligibilityType { get; init; }
    public string? SchoolName { get; init; }

    /// <summary>
    /// HMAC hash (via <c>IIdentifierHasher.Hash</c>) of the matched child's state identifier.
    /// Matches <c>UserCases.SourceChildIdHash</c> for the same child; null when not linkable.
    /// </summary>
    public string? SourceChildIdHash { get; init; }
}
