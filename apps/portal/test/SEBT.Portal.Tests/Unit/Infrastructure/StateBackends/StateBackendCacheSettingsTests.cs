using SEBT.Portal.Infrastructure.StateBackends;

namespace SEBT.Portal.Tests.Unit.Infrastructure.StateBackends;

public class StateBackendCacheSettingsTests
{
    [Fact]
    public void Defaults_AreDisabledAndValid()
    {
        var settings = new StateBackendCacheSettings();

        Assert.False(settings.Enabled);
        Assert.Empty(settings.Validate());
    }

    [Theory]
    [InlineData(0, 60, 1, "TtlMinutes")]
    [InlineData(15, -1, 1, "NegativeCacheSeconds")]
    [InlineData(15, 60, 0, "LocalCacheExpirationSeconds")]
    public void Validate_RejectsOutOfRangeValues(
        int ttlMinutes, int negativeCacheSeconds, int localCacheExpirationSeconds, string expectedSetting)
    {
        var settings = new StateBackendCacheSettings
        {
            TtlMinutes = ttlMinutes,
            NegativeCacheSeconds = negativeCacheSeconds,
            LocalCacheExpirationSeconds = localCacheExpirationSeconds,
        };

        string problem = Assert.Single(settings.Validate());
        Assert.Contains(expectedSetting, problem);
    }
}
