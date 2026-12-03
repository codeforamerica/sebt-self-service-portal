using Microsoft.Extensions.Options;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Seeding;

namespace SEBT.Portal.Infrastructure.Configuration.Validators;

/// <summary>
/// Rejects unknown <c>Seeding:ScenarioSets</c> names at startup, so a typo stops the app
/// with a clear message instead of failing later inside seeding or the mock household repository.
/// </summary>
public class SeedingSettingsValidator : IValidateOptions<SeedingSettings>
{
    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, SeedingSettings options)
    {
        var unknown = SeedScenarioSets.FindUnknown(options.ScenarioSets);

        return unknown.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(SeedScenarioSets.DescribeUnknown(unknown));
    }
}
