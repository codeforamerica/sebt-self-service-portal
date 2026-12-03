using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Seeding;

namespace SEBT.Portal.Tests.Unit.AppSettings;

public class SeedingSettingsTests
{
    [Fact]
    public void BuildEmail_UsesOverride_ForCoLoadedScenario()
    {
        var settings = new SeedingSettings
        {
            EmailPattern = "{0}@example.com",
            CoLoadedSeedEmailOverride = "co-loaded-override@example.com",
        };

        Assert.Equal("co-loaded-override@example.com", settings.BuildEmail(SeedScenarios.CoLoaded.Name));
    }

    [Fact]
    public void BuildEmail_UsesPattern_WhenOverrideUnset()
    {
        var settings = new SeedingSettings { EmailPattern = "{0}@example.com" };

        Assert.Equal("co-loaded@example.com", settings.BuildEmail(SeedScenarios.CoLoaded.Name));
    }

    [Fact]
    public void BuildEmail_UsesPattern_ForNonCoLoadedScenario_EvenWithOverride()
    {
        var settings = new SeedingSettings
        {
            EmailPattern = "{0}@example.com",
            CoLoadedSeedEmailOverride = "override@example.com",
        };

        Assert.Equal("verified@example.com", settings.BuildEmail(SeedScenarios.Verified.Name));
    }

    [Fact]
    public void IncludesScenario_WhenSetsEmpty_IncludesEveryPersona()
    {
        var settings = new SeedingSettings();

        Assert.All(SeedScenarios.AllScenarios, scenario => Assert.True(settings.IncludesScenario(scenario)));
    }

    [Fact]
    public void IncludesScenario_WhenSetListed_IncludesOnlyThatSet()
    {
        var settings = new SeedingSettings { ScenarioSets = [SeedScenarioSets.CardStatus] };

        Assert.True(settings.IncludesScenario(SeedScenarios.CardFrozen));
        Assert.False(settings.IncludesScenario(SeedScenarios.CoLoaded));
        Assert.False(settings.IncludesScenario(SeedScenarios.SummerActive));
    }

    [Fact]
    public void IncludesScenario_WhenSetUnknown_Throws()
    {
        var settings = new SeedingSettings { ScenarioSets = ["not-a-set"] };

        var ex = Assert.Throws<InvalidOperationException>(() => settings.IncludesScenario(SeedScenarios.CoLoaded));
        Assert.Contains("not-a-set", ex.Message);
    }
}
