namespace SEBT.Portal.Core.Models.Household;

/// <summary>
/// State-issued identifiers for one Summer EBT case displayed to a portal user.
/// </summary>
/// <param name="CaseId">The portal's Summer EBT case ID.</param>
/// <param name="ApplicationId">The application ID, when the case is application-based.</param>
/// <param name="ApplicationStudentId">The per-child application ID, when the case is application-based.</param>
/// <param name="SourceChildId">The state's child ID for every case; links the case to Enrollment Checker results.</param>
public sealed record UserCaseIdentifiers(
    string CaseId,
    string? ApplicationId,
    string? ApplicationStudentId,
    string? SourceChildId = null);
