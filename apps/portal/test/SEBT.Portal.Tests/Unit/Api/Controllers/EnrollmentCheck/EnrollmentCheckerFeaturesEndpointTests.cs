using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.FeatureManagement;
using NSubstitute;
using SEBT.Portal.Api;
using SEBT.Portal.Api.Controllers.EnrollmentCheck;
using SEBT.Portal.Api.Models.EnrollmentCheck;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Services;

namespace SEBT.Portal.Tests.Unit.Api.Controllers.EnrollmentCheck;

public class EnrollmentCheckerFeaturesEndpointTests
{
    private static readonly Dictionary<string, string> DefaultMessage = new()
    {
        ["en"] = "The enrollment checker may be temporarily unavailable due to system maintenance.",
        ["es"] = "El verificador de inscripción puede no estar disponible temporalmente debido a mantenimiento del sistema.",
    };

    private static readonly IncomeEligibilitySettings DefaultIncomeEligibility = new()
    {
        BaseThreshold = 28953m,
        PerMemberIncrement = 10175m,
        MaxHouseholdSize = 8,
    };

    private readonly IFeatureManager _featureManager = Substitute.For<IFeatureManager>();
    private readonly IOptionsMonitor<EnrollmentCheckerSettings> _settings =
        Substitute.For<IOptionsMonitor<EnrollmentCheckerSettings>>();
    private readonly IOutagePageStateResolver _outagePageStateResolver =
        Substitute.For<IOutagePageStateResolver>();
    private readonly ISitewideBannerResolver _sitewideBannerResolver =
        Substitute.For<ISitewideBannerResolver>();
    private readonly EnrollmentCheckController _controller = new();

    public EnrollmentCheckerFeaturesEndpointTests()
    {
        _settings.CurrentValue.Returns(new EnrollmentCheckerSettings
        {
            IncomeEligibility = DefaultIncomeEligibility,
        });
        UseBanner(enabled: false, DefaultMessage, "warning");
    }

    private void UseBanner(
        bool enabled,
        Dictionary<string, string> message,
        string type,
        bool dismissible = false,
        string[]? pages = null) =>
        _sitewideBannerResolver.ResolveAsync(SitewideBannerSurface.EnrollmentChecker)
            .Returns(new SitewideBannerState(enabled, message, type, dismissible, pages ?? Array.Empty<string>()));

    private Task<IActionResult> GetFeatures() =>
        _controller.GetFeatures(_featureManager, _settings, _outagePageStateResolver, _sitewideBannerResolver);

    private static EnrollmentCheckerFeaturesResponse AssertOkResponse(IActionResult result)
    {
        var okResult = Assert.IsType<OkObjectResult>(result);
        return Assert.IsType<EnrollmentCheckerFeaturesResponse>(okResult.Value);
    }

    [Fact]
    public async Task GetFeatures_WhenBannerEnabled_ReturnsSitewideBannerStateAndMirrorsItInMaintenanceBanner()
    {
        UseBanner(enabled: true, DefaultMessage, "error");

        var response = AssertOkResponse(await GetFeatures());

        Assert.True(response.SitewideBanner.Enabled);
        Assert.Equal(DefaultMessage, response.SitewideBanner.Message);
        Assert.Equal("error", response.SitewideBanner.Type);
        Assert.True(response.MaintenanceBanner.Enabled);
        Assert.Equal(DefaultMessage, response.MaintenanceBanner.Message);
    }

    [Fact]
    public async Task GetFeatures_ReturnsDismissibleAndPagesInSitewideBanner()
    {
        UseBanner(enabled: true, DefaultMessage, "info", dismissible: true, pages: new[] { "/", "/check" });

        var response = AssertOkResponse(await GetFeatures());

        Assert.True(response.SitewideBanner.Dismissible);
        Assert.Equal(new[] { "/", "/check" }, response.SitewideBanner.Pages);
    }

    [Fact]
    public async Task GetFeatures_WhenBannerDisabled_ReturnsDisabledInBothFields()
    {
        UseBanner(enabled: false, DefaultMessage, "warning");

        var response = AssertOkResponse(await GetFeatures());

        Assert.False(response.SitewideBanner.Enabled);
        Assert.False(response.MaintenanceBanner.Enabled);
        Assert.Equal(DefaultMessage, response.MaintenanceBanner.Message);
    }

    [Fact]
    public async Task GetFeatures_ResolvesBannerOnEachRequest_SoHotReloadedValuesApply()
    {
        var first = AssertOkResponse(await GetFeatures());

        var updatedMessage = new Dictionary<string, string> { ["en"] = "Extended maintenance." };
        UseBanner(enabled: true, updatedMessage, "error");

        var second = AssertOkResponse(await GetFeatures());

        Assert.Equal(DefaultMessage, first.SitewideBanner.Message);
        Assert.Equal(updatedMessage, second.SitewideBanner.Message);
        Assert.Equal(updatedMessage, second.MaintenanceBanner.Message);
    }

    [Fact]
    public async Task GetFeatures_WhenOutagePageActive_ReturnsOutagePageEnabled()
    {
        _outagePageStateResolver.ResolveAsync(OutageTarget.EnrollmentChecker)
            .Returns(new OutagePageState(IsActive: true, ScheduleIsAuthority: false));

        var response = AssertOkResponse(await GetFeatures());

        Assert.True(response.OutagePage.Enabled);
    }

    [Fact]
    public async Task GetFeatures_WhenOutagePageInactive_ReturnsOutagePageDisabled()
    {
        _outagePageStateResolver.ResolveAsync(OutageTarget.EnrollmentChecker)
            .Returns(new OutagePageState(IsActive: false, ScheduleIsAuthority: false));

        var response = AssertOkResponse(await GetFeatures());

        Assert.False(response.OutagePage.Enabled);
    }

    [Fact]
    public async Task GetFeatures_OutageStateDoesNotAffectBannerFields()
    {
        // The outage page is additive; the maintenance banner mechanism stays independent.
        UseBanner(enabled: true, DefaultMessage, "warning");
        _outagePageStateResolver.ResolveAsync(OutageTarget.EnrollmentChecker)
            .Returns(new OutagePageState(IsActive: true, ScheduleIsAuthority: false));

        var response = AssertOkResponse(await GetFeatures());

        Assert.True(response.SitewideBanner.Enabled);
        Assert.True(response.MaintenanceBanner.Enabled);
        Assert.Equal(DefaultMessage, response.MaintenanceBanner.Message);
        Assert.True(response.OutagePage.Enabled);
    }

    [Fact]
    public async Task GetFeatures_WhenIncomeEligibilityFlagEnabled_ReturnsConfiguredThresholds()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnableCheckerIncomeEligibility).Returns(true);

        var response = AssertOkResponse(await GetFeatures());

        Assert.NotNull(response.IncomeEligibility);
        Assert.Equal(28953m, response.IncomeEligibility.BaseThreshold);
        Assert.Equal(10175m, response.IncomeEligibility.PerMemberIncrement);
        Assert.Equal(8, response.IncomeEligibility.MaxHouseholdSize);
    }

    private void UseIncomeEligibility(IncomeEligibilitySettings incomeEligibility) =>
        _settings.CurrentValue.Returns(new EnrollmentCheckerSettings
        {
            IncomeEligibility = incomeEligibility,
        });

    [Fact]
    public async Task GetFeatures_WhenFlagEnabledButFiguresZeroed_OmitsThresholds()
    {
        // The shipped defaults are zeroes. Serving them would screen every household
        // against $0 and offer a size selector with no options.
        _featureManager.IsEnabledAsync(FeatureFlags.EnableCheckerIncomeEligibility).Returns(true);
        UseIncomeEligibility(new IncomeEligibilitySettings());

        var response = AssertOkResponse(await GetFeatures());

        Assert.Null(response.IncomeEligibility);
    }

    [Fact]
    public async Task GetFeatures_WhenFlagEnabledButMaxHouseholdSizeZero_OmitsThresholds()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnableCheckerIncomeEligibility).Returns(true);
        UseIncomeEligibility(new IncomeEligibilitySettings
        {
            BaseThreshold = 28953m,
            PerMemberIncrement = 10175m,
            MaxHouseholdSize = 0,
        });

        var response = AssertOkResponse(await GetFeatures());

        Assert.Null(response.IncomeEligibility);
    }

    [Fact]
    public async Task GetFeatures_WhenFlagEnabledButBaseThresholdZero_OmitsThresholds()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnableCheckerIncomeEligibility).Returns(true);
        UseIncomeEligibility(new IncomeEligibilitySettings
        {
            BaseThreshold = 0m,
            PerMemberIncrement = 10175m,
            MaxHouseholdSize = 8,
        });

        var response = AssertOkResponse(await GetFeatures());

        Assert.Null(response.IncomeEligibility);
    }

    [Fact]
    public async Task GetFeatures_WhenFlagEnabledAndIncrementZero_ReturnsThresholds()
    {
        // A flat threshold that does not rise with household size is a valid
        // configuration, so only the base and the size cap gate the figures.
        _featureManager.IsEnabledAsync(FeatureFlags.EnableCheckerIncomeEligibility).Returns(true);
        UseIncomeEligibility(new IncomeEligibilitySettings
        {
            BaseThreshold = 28953m,
            PerMemberIncrement = 0m,
            MaxHouseholdSize = 8,
        });

        var response = AssertOkResponse(await GetFeatures());

        Assert.NotNull(response.IncomeEligibility);
        Assert.Equal(0m, response.IncomeEligibility.PerMemberIncrement);
    }

    [Fact]
    public async Task GetFeatures_WhenIncomeEligibilityFlagDisabled_OmitsThresholds()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnableCheckerIncomeEligibility).Returns(false);

        var response = AssertOkResponse(await GetFeatures());

        // Null rather than zeroed: the checker withdraws the tool instead of
        // screening every household against a $0 threshold.
        Assert.Null(response.IncomeEligibility);
    }

    [Fact]
    public async Task GetFeatures_IncomeEligibilityReadsCurrentValue_SoAppConfigReloadsApply()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnableCheckerIncomeEligibility).Returns(true);
        _settings.CurrentValue.Returns(new EnrollmentCheckerSettings
        {
            IncomeEligibility = new IncomeEligibilitySettings
            {
                BaseThreshold = 30000m,
                PerMemberIncrement = 11000m,
                MaxHouseholdSize = 10,
            },
        });

        var response = AssertOkResponse(await GetFeatures());

        Assert.NotNull(response.IncomeEligibility);
        Assert.Equal(30000m, response.IncomeEligibility.BaseThreshold);
        Assert.Equal(10, response.IncomeEligibility.MaxHouseholdSize);
    }

    [Fact]
    public async Task GetFeatures_WhenApplyFlagEnabled_ReportsApplicationsOpen()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnableApply).Returns(true);

        var response = AssertOkResponse(await GetFeatures());

        Assert.True(response.Apply.Enabled);
    }

    [Fact]
    public async Task GetFeatures_WhenApplyFlagUnset_ReportsApplicationsClosed()
    {
        // IFeatureManager returns false for a flag nobody configured, and the checker
        // hides its apply UI on false — the safe direction once the window has ended.
        var response = AssertOkResponse(await GetFeatures());

        Assert.False(response.Apply.Enabled);
    }

    [Fact]
    public async Task GetFeatures_WhenEnrollmentFlagEnabled_ReportsSeasonEnrolling()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnableEnrollment).Returns(true);

        var response = AssertOkResponse(await GetFeatures());

        Assert.True(response.Enrollment.Enabled);
    }

    [Fact]
    public async Task GetFeatures_WhenEnrollmentFlagDisabled_ReportsSeasonClosed()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnableEnrollment).Returns(false);

        var response = AssertOkResponse(await GetFeatures());

        Assert.False(response.Enrollment.Enabled);
    }

    [Fact]
    public async Task GetFeatures_EnrollmentAndApplyAreIndependent()
    {
        // A state can pause applications while it keeps enrolling, so the checker must be
        // able to hide apply links without switching to past-tense season copy.
        _featureManager.IsEnabledAsync(FeatureFlags.EnableEnrollment).Returns(true);
        _featureManager.IsEnabledAsync(FeatureFlags.EnableApply).Returns(false);

        var response = AssertOkResponse(await GetFeatures());

        Assert.True(response.Enrollment.Enabled);
        Assert.False(response.Apply.Enabled);
    }

    [Fact]
    public void GetFeatures_HasDedicatedRateLimitPolicy()
    {
        var attribute = typeof(EnrollmentCheckController)
            .GetMethod(nameof(EnrollmentCheckController.GetFeatures))!
            .GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(RateLimitPolicies.CheckerFeatures, attribute.PolicyName);
        // The features poll must not share the enrollment-check partition: open checker
        // tabs polling once a minute would drain the per-IP budget real checks need.
        Assert.NotEqual(RateLimitPolicies.EnrollmentCheck, attribute.PolicyName);
    }
}
