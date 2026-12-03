using SEBT.Portal.Core.Models.Auth;

namespace SEBT.Portal.Core.Seeding;

/// <summary>
/// A seed persona. <see cref="Name"/> is the email local-part passed to
/// <see cref="AppSettings.SeedingSettings.BuildEmail"/>. <see cref="Set"/> is a
/// <see cref="SeedScenarioSets"/> value selected by <c>Seeding:ScenarioSets</c>.
/// </summary>
public record SeedScenario(string Name, UserIalLevel IalLevel, string Set);
