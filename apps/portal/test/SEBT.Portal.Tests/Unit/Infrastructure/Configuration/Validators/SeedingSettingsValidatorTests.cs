using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Seeding;
using SEBT.Portal.Infrastructure.Configuration.Validators;

namespace SEBT.Portal.Tests.Unit.Infrastructure.Configuration.Validators;

public class SeedingSettingsValidatorTests
{
    private readonly SeedingSettingsValidator _validator = new();

    [Fact]
    public void Validate_DefaultSettings_Succeeds()
    {
        var result = _validator.Validate(null, new SeedingSettings());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_KnownSets_Succeeds()
    {
        var settings = new SeedingSettings
        {
            ScenarioSets = [SeedScenarioSets.Core, "Card-Status", " benefit-window "],
        };

        var result = _validator.Validate(null, settings);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_UnknownSet_FailsAndNamesIt()
    {
        var settings = new SeedingSettings { ScenarioSets = [SeedScenarioSets.Core, "card-stauts"] };

        var result = _validator.Validate(null, settings);

        Assert.True(result.Failed);
        Assert.Contains("card-stauts", result.FailureMessage);
        Assert.Contains(SeedScenarioSets.CardStatus, result.FailureMessage);
    }
}
