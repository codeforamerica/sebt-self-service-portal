namespace SEBT.Portal.Core.AppSettings;

/// <summary>
/// Constants for feature flag names used across the portal.
/// Names must contain only alphanumeric characters and underscores to satisfy both
/// the FeatureFlagQueryService validator and AWS AppConfig naming requirements.
/// </summary>
public static class FeatureFlags
{
    /// <summary>
    /// When enabled, the portal drops enrollment check candidates (Match/PossibleMatch)
    /// where neither the date of birth nor the full name (first + last) exactly matches
    /// what was submitted. Defaults to true for CO via appsettings.co.json.
    /// </summary>
    public const string EnrollmentCheckRequiresAtLeastOneExactMatchedField =
        "enrollment_check_requires_at_least_one_exact_matched_field";

    /// <summary>
    /// When enabled, the dashboard requests household data without card details (CO's come from
    /// CBMS FIS) first, then loads them in a follow-up request. Defaults to false; CO turns it on.
    /// </summary>
    public const string DeferEbtCardDataLoading = "defer_ebt_card_data_loading";

    /// <summary>
    /// When enabled, household data responses include hashed application and case identifiers
    /// so analytics events can be joined to state data without exposing raw IDs. Defaults to false.
    /// </summary>
    public const string EnableHouseholdAnalyticsIdentifiers = "enable_household_analytics_identifiers";

    /// <summary>
    /// When enabled, the diagnostic test-error endpoints under /api/test-error are active.
    /// Disabled by default; enable in Development or staging via appsettings.Development.json
    /// or AWS AppConfig. Never enable in production. Not included in the public feature-flag map.
    /// </summary>
    public const string TestErrorEndpointsEnabled = "test_error_endpoints_enabled";

    /// <summary>
    /// When enabled, OTP validation may be bypassed for the DAST scanner account in
    /// non-production environments. See <see cref="OtpBypassSettings"/>. Never enable
    /// in production. Not included in the public feature-flag map.
    /// </summary>
    public const string BypassOtp = "bypass_otp";

    /// <summary>
    /// When enabled, the portal shows a sitewide outage page instead of normal routes.
    /// State partners can toggle via appsettings.{State}.json or AWS AppConfig.
    /// </summary>
    public const string OutagePageEnabled = "outage_page_enabled";

    /// <summary>
    /// When enabled, the portal shows a sitewide banner. Copy and type come from the
    /// SitewideBanner:Portal settings (see <see cref="SitewideBannerSettings"/>); the portal polls
    /// GET /api/features/sitewide-banner, so toggling via AWS AppConfig needs no redeploy.
    /// </summary>
    public const string EnablePortalSitewideBanner = "enable_portal_sitewide_banner";

    /// <summary>
    /// When enabled, the standalone enrollment checker app shows a sitewide banner. Copy and type come
    /// from the SitewideBanner:EnrollmentChecker settings (see <see cref="SitewideBannerSettings"/>);
    /// the checker polls the enrollment features endpoint, so no checker redeploy is required.
    /// </summary>
    public const string EnableCheckerSitewideBanner = "enable_checker_sitewide_banner";

    /// <summary>
    /// When enabled, the standalone enrollment checker app shows a sitewide outage page
    /// instead of normal routes. Manual counterpart to OutageSchedule windows targeting
    /// EnrollmentChecker: with no such windows configured, this flag is the authority
    /// (for unscheduled emergencies); when windows targeting the checker exist, the
    /// schedule wins and this flag is ignored. Toggle at runtime via AWS AppConfig; the
    /// checker polls the enrollment features endpoint, so no checker redeploy is required.
    /// </summary>
    public const string CheckerOutagePageEnabled = "checker_outage_page_enabled";

    /// <summary>
    /// When enabled, household lookup, card replacement, address update, enrollment check,
    /// and state-backend health go through <c>ConfigurableStateBackend</c> instead of the
    /// MEF state plugins. Defaults to false (plugins remain the live path). Requires
    /// <c>StateBackend:ConfigPath</c> to point at a valid YAML bundle; enabling the flag
    /// without that path fails the request. Toggle at runtime via AWS AppConfig.
    /// This is a backend dark-launch switch, not a UI flag.
    /// </summary>
    public const string UseConfigurableStateBackend = "use_configurable_state_backend";

    /// <summary>
    /// When enabled, applications are open: the portal and the enrollment checker may
    /// show apply links. Both also need an apply destination configured; off hides the
    /// apply UI regardless. Unset reads as disabled, so applications stay closed unless
    /// a state opens them.
    /// </summary>
    public const string EnableApply = "enable_apply";

    /// <summary>
    /// When enabled, the season is still enrolling. Off switches the enrollment checker to
    /// past-tense copy ("was your student enrolled?") and drops every apply path. Wider than
    /// <see cref="EnableApply"/>, which covers only the application window inside a season —
    /// a state can pause applications while it keeps enrolling. Set true in the base
    /// appsettings so an unset flag cannot close a state's season.
    /// </summary>
    public const string EnableEnrollment = "enable_enrollment";

    /// <summary>
    /// When enabled, the enrollment checker offers income screening on its not-enrolled
    /// result. Thresholds come from EnrollmentChecker:IncomeEligibility (see
    /// <see cref="IncomeEligibilitySettings"/>). Disabling withdraws the tool rather than
    /// screening against stale figures.
    /// </summary>
    public const string EnableCheckerIncomeEligibility = "enable_checker_income_eligibility";

    /// <summary>
    /// When enabled outside Production, household reads and writes use
    /// <c>MockHouseholdRepository</c> instead of the state connector. Ignored when
    /// the host is Production. Takes effect on the next request.
    /// </summary>
    public const string UseMockHouseholdData = "use_mock_household_data";

    /// <summary>
    /// When enabled outside Production, the Colorado connector returns mock CBMS
    /// responses and does not require CBMS credentials. Ignored when
    /// <c>ASPNETCORE_ENVIRONMENT</c> is Production, matching the host
    /// default. Takes effect on the next request. The connector reads
    /// <c>FeatureManagement:use_mock_cbms_responses</c>.
    /// </summary>
    public const string UseMockCbmsResponses = "use_mock_cbms_responses";
}
