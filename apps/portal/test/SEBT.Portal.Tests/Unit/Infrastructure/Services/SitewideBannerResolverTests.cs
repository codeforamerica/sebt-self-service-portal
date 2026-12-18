using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.FeatureManagement;
using NSubstitute;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Services;
using SEBT.Portal.Infrastructure.Services;

namespace SEBT.Portal.Tests.Unit.Infrastructure.Services;

public class SitewideBannerResolverTests
{
    private readonly IFeatureManager _featureManager = Substitute.For<IFeatureManager>();
    private readonly IOptionsMonitor<SitewideBannerSettings> _settings =
        Substitute.For<IOptionsMonitor<SitewideBannerSettings>>();
    private readonly ILogger<SitewideBannerResolver> _logger = Substitute.For<ILogger<SitewideBannerResolver>>();

    public SitewideBannerResolverTests()
    {
        _settings.CurrentValue.Returns(new SitewideBannerSettings());
    }

    private SitewideBannerResolver CreateResolver() => new(_featureManager, _settings, _logger);

    private static SitewideBannerSurfaceSettings Pick(SitewideBannerSettings settings, SitewideBannerSurface surface) =>
        surface == SitewideBannerSurface.Portal ? settings.Portal : settings.EnrollmentChecker;

    private void Configure(SitewideBannerSurface surface, Action<SitewideBannerSurfaceSettings> configure)
    {
        var settings = new SitewideBannerSettings();
        configure(Pick(settings, surface));
        _settings.CurrentValue.Returns(settings);
    }

    private void VerifyLogged(LogLevel level) =>
        _logger.Received(1).Log(
            level,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());

    [Fact]
    public async Task Portal_ReadsOnlyThePortalFlag()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnablePortalSitewideBanner).Returns(true);

        var portal = await CreateResolver().ResolveAsync(SitewideBannerSurface.Portal);
        var checker = await CreateResolver().ResolveAsync(SitewideBannerSurface.EnrollmentChecker);

        Assert.True(portal.Enabled);
        Assert.False(checker.Enabled);
    }

    [Fact]
    public async Task EnrollmentChecker_ReadsOnlyTheCheckerFlag()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnableCheckerSitewideBanner).Returns(true);

        var portal = await CreateResolver().ResolveAsync(SitewideBannerSurface.Portal);
        var checker = await CreateResolver().ResolveAsync(SitewideBannerSurface.EnrollmentChecker);

        Assert.False(portal.Enabled);
        Assert.True(checker.Enabled);
    }

    [Theory]
    [InlineData(SitewideBannerSurface.Portal)]
    [InlineData(SitewideBannerSurface.EnrollmentChecker)]
    public async Task Message_ComesFromTheSurfacesOwnSection(SitewideBannerSurface surface)
    {
        var settings = new SitewideBannerSettings();
        settings.Portal.Message["en"] = "portal copy";
        settings.EnrollmentChecker.Message["en"] = "checker copy";
        _settings.CurrentValue.Returns(settings);

        var state = await CreateResolver().ResolveAsync(surface);

        var expected = surface == SitewideBannerSurface.Portal ? "portal copy" : "checker copy";
        Assert.Equal(expected, state.Message["en"]);
    }

    [Theory]
    [InlineData(SitewideBannerSurface.Portal)]
    [InlineData(SitewideBannerSurface.EnrollmentChecker)]
    public async Task Message_DropsBlankAndWhitespaceValues(SitewideBannerSurface surface)
    {
        Configure(surface, s =>
        {
            s.Message["en"] = "Hello";
            s.Message["es"] = "   ";
            s.Message["fr"] = "";
        });

        var state = await CreateResolver().ResolveAsync(surface);

        Assert.Equal(new Dictionary<string, string> { ["en"] = "Hello" }, state.Message);
    }

    [Theory]
    [InlineData("info", "info")]
    [InlineData("success", "success")]
    [InlineData("warning", "warning")]
    [InlineData("error", "error")]
    [InlineData("WARNING", "warning")]
    [InlineData("Error", "error")]
    public async Task Type_ValidValuesAreLowercased(string configured, string expected)
    {
        Configure(SitewideBannerSurface.Portal, s => s.Type = configured);

        var state = await CreateResolver().ResolveAsync(SitewideBannerSurface.Portal);

        Assert.Equal(expected, state.Type);
        _logger.DidNotReceiveWithAnyArgs().Log(default, default, default!, default, default!);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Type_NullOrEmptyDefaultsToInfoWithoutLogging(string? configured)
    {
        Configure(SitewideBannerSurface.EnrollmentChecker, s => s.Type = configured);

        var state = await CreateResolver().ResolveAsync(SitewideBannerSurface.EnrollmentChecker);

        Assert.Equal("info", state.Type);
        _logger.DidNotReceiveWithAnyArgs().Log(default, default, default!, default, default!);
    }

    [Fact]
    public async Task Type_UnknownValueFallsBackToInfoAndLogsWarningNamingIt()
    {
        Configure(SitewideBannerSurface.Portal, s => s.Type = "danger");

        var state = await CreateResolver().ResolveAsync(SitewideBannerSurface.Portal);

        Assert.Equal("info", state.Type);
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("danger")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task ReadsCurrentValueOnEachCall_SoHotReloadedValuesApply()
    {
        Configure(SitewideBannerSurface.Portal, s =>
        {
            s.Message["en"] = "first";
            s.Type = "info";
        });
        var resolver = CreateResolver();

        var first = await resolver.ResolveAsync(SitewideBannerSurface.Portal);

        Configure(SitewideBannerSurface.Portal, s =>
        {
            s.Message["en"] = "second";
            s.Type = "error";
        });

        var second = await resolver.ResolveAsync(SitewideBannerSurface.Portal);

        Assert.Equal("first", first.Message["en"]);
        Assert.Equal("info", first.Type);
        Assert.Equal("second", second.Message["en"]);
        Assert.Equal("error", second.Type);
    }

    [Theory]
    [InlineData(SitewideBannerSurface.Portal)]
    [InlineData(SitewideBannerSurface.EnrollmentChecker)]
    public async Task WhenReadingSettingsThrows_ReturnsDisabledAndLogsError(SitewideBannerSurface surface)
    {
        _featureManager.IsEnabledAsync(Arg.Any<string>()).Returns(true);
        _settings.CurrentValue.Returns(_ => throw new InvalidOperationException("bad binder value"));

        var state = await CreateResolver().ResolveAsync(surface);

        Assert.False(state.Enabled);
        Assert.Empty(state.Message);
        Assert.Equal("info", state.Type);
        Assert.False(state.Dismissible);
        Assert.Empty(state.Pages);
        VerifyLogged(LogLevel.Error);
    }

    [Fact]
    public async Task WhenNoCopyConfigured_ReturnsEmptyMessage()
    {
        _featureManager.IsEnabledAsync(FeatureFlags.EnablePortalSitewideBanner).Returns(true);

        var state = await CreateResolver().ResolveAsync(SitewideBannerSurface.Portal);

        Assert.True(state.Enabled);
        Assert.Empty(state.Message);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData(" true ", true)]
    [InlineData("false", false)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    public async Task Dismissible_IsReadLeniently_WithoutLoggingForValidOrBlankValues(string? configured, bool expected)
    {
        Configure(SitewideBannerSurface.Portal, s => s.Dismissible = configured);

        var state = await CreateResolver().ResolveAsync(SitewideBannerSurface.Portal);

        Assert.Equal(expected, state.Dismissible);
        _logger.DidNotReceiveWithAnyArgs().Log(default, default, default!, default, default!);
    }

    [Fact]
    public async Task Dismissible_UnparseableValueIsFalseAndLogsWarningNamingSurfaceAndValue()
    {
        Configure(SitewideBannerSurface.EnrollmentChecker, s => s.Dismissible = "yes");

        var state = await CreateResolver().ResolveAsync(SitewideBannerSurface.EnrollmentChecker);

        Assert.False(state.Dismissible);
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("yes") && o.ToString()!.Contains("EnrollmentChecker")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Theory]
    [InlineData(SitewideBannerSurface.Portal)]
    [InlineData(SitewideBannerSurface.EnrollmentChecker)]
    public async Task Pages_AreTrimmedAndBlankEntriesDropped(SitewideBannerSurface surface)
    {
        Configure(surface, s => s.Pages = new List<string> { " /login ", "", "   ", "/dashboard/" });

        var state = await CreateResolver().ResolveAsync(surface);

        Assert.Equal(new[] { "/login", "/dashboard/" }, state.Pages);
    }

    [Fact]
    public async Task Pages_DefaultToEmpty()
    {
        var state = await CreateResolver().ResolveAsync(SitewideBannerSurface.Portal);

        Assert.Empty(state.Pages);
    }
}
