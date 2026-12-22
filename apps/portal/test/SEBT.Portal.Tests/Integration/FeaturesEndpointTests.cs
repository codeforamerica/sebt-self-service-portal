using System.Net;
using System.Net.Http.Json;
using SEBT.Portal.Core.AppSettings;

namespace SEBT.Portal.Tests.Integration;

[Collection("Integration")]
[Trait("Category", "Integration")]
public class FeaturesEndpointTests : IClassFixture<PortalWebApplicationFactory>
{
    private readonly HttpClient _client;

    public FeaturesEndpointTests(PortalWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetFeatures_WithoutAuth_ReturnsPublicFlagsAndOmitsSensitiveFlags()
    {
        using var response = await _client.GetAsync("/api/features");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var flags = await response.Content.ReadFromJsonAsync<Dictionary<string, bool>>();
        Assert.NotNull(flags);

        Assert.False(flags.ContainsKey(FeatureFlags.BypassOtp));
        Assert.False(flags.ContainsKey(FeatureFlags.TestErrorEndpointsEnabled));
        Assert.False(flags.ContainsKey(FeatureFlags.UseMockHouseholdData));
        Assert.False(flags.ContainsKey(FeatureFlags.UseMockCbmsResponses));
        Assert.True(flags.ContainsKey(FeatureFlags.OutagePageEnabled));
        Assert.True(flags.ContainsKey(FeatureFlags.EnablePortalSitewideBanner));
    }

    [Fact]
    public async Task GetSitewideBanner_WithoutAuth_ReturnsCamelCaseBannerState()
    {
        using var response = await _client.GetAsync("/api/features/sitewide-banner");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(System.Text.Json.JsonValueKind.False, root.GetProperty("enabled").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Object, root.GetProperty("message").ValueKind);
        Assert.Equal("info", root.GetProperty("type").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.False, root.GetProperty("dismissible").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Array, root.GetProperty("pages").ValueKind);
        Assert.Equal(0, root.GetProperty("pages").GetArrayLength());
    }
}
