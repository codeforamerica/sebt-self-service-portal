using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NSubstitute;
using SEBT.Portal.Api;
using SEBT.Portal.Api.Controllers;
using SEBT.Portal.Api.Models;
using SEBT.Portal.Core.Services;
using SEBT.Portal.Kernel.Services;

namespace SEBT.Portal.Tests.Unit.Api.Controllers;

public class FeaturesControllerSitewideBannerTests
{
    private readonly ISitewideBannerResolver _resolver = Substitute.For<ISitewideBannerResolver>();
    private readonly FeaturesController _controller = new(Substitute.For<IFeatureFlagQueryService>());

    [Fact]
    public async Task GetSitewideBanner_ReturnsPortalBannerState()
    {
        _resolver.ResolveAsync(SitewideBannerSurface.Portal).Returns(new SitewideBannerState(
            true,
            new Dictionary<string, string> { ["en"] = "Heads up" },
            "warning",
            true,
            new[] { "/login", "/" }));

        var result = await _controller.GetSitewideBanner(_resolver);

        var response = Assert.IsType<SitewideBannerResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.True(response.Enabled);
        Assert.Equal("Heads up", response.Message["en"]);
        Assert.Equal("warning", response.Type);
        Assert.True(response.Dismissible);
        Assert.Equal(new[] { "/login", "/" }, response.Pages);
    }

    [Fact]
    public async Task GetSitewideBanner_WhenDisabled_ReturnsDisabledState()
    {
        _resolver.ResolveAsync(SitewideBannerSurface.Portal).Returns(
            new SitewideBannerState(false, new Dictionary<string, string>(), "info", false, Array.Empty<string>()));

        var result = await _controller.GetSitewideBanner(_resolver);

        var response = Assert.IsType<SitewideBannerResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.False(response.Enabled);
        Assert.Empty(response.Message);
        Assert.Equal("info", response.Type);
        Assert.False(response.Dismissible);
        Assert.Empty(response.Pages);
    }

    [Fact]
    public void GetSitewideBanner_HasDedicatedRateLimitPolicy()
    {
        var attribute = typeof(FeaturesController)
            .GetMethod(nameof(FeaturesController.GetSitewideBanner))!
            .GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(RateLimitPolicies.SitewideBanner, attribute.PolicyName);
        Assert.NotEqual(RateLimitPolicies.CheckerFeatures, attribute.PolicyName);
    }

    [Fact]
    public void GetSitewideBanner_IsRoutedUnderFeatures()
    {
        var route = typeof(FeaturesController)
            .GetMethod(nameof(FeaturesController.GetSitewideBanner))!
            .GetCustomAttribute<HttpGetAttribute>();

        Assert.Equal("sitewide-banner", route?.Template);
    }
}
