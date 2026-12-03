namespace SEBT.Portal.Core.Seeding;

/// <summary>
/// Named groups of seed personas. <c>Seeding:ScenarioSets</c> chooses which groups
/// <c>DatabaseSeeder</c> and <c>MockHouseholdRepository</c> load.
/// </summary>
public static class SeedScenarioSets
{
    /// <summary>Baseline households: benefit link, application status, id-proofing, and name casing.</summary>
    public const string Core = "core";

    /// <summary>Card lifecycle: undeliverable, frozen, not activated, deactivated, active, damaged, stolen, lost, and processed.</summary>
    public const string CardStatus = "card-status";

    /// <summary>Benefit window and a lost card, for replacement-cutoff checks.</summary>
    public const string BenefitWindow = "benefit-window";

    /// <summary>One household with both a summer-EBT case and a benefit-linked SNAP case.</summary>
    public const string MixedEligibility = "mixed-eligibility";

    /// <summary>Benefit-linked households with id proofing not started, no children, or no application.</summary>
    public const string BenefitMatchEdges = "benefit-match-edges";

    /// <summary>Several small summer-EBT households with one child each.</summary>
    public const string SimpleHouseholds = "simple-households";

    /// <summary>Every set name <c>Seeding:ScenarioSets</c> accepts.</summary>
    public static readonly IReadOnlyList<string> All =
    [
        Core,
        CardStatus,
        BenefitWindow,
        MixedEligibility,
        BenefitMatchEdges,
        SimpleHouseholds,
    ];

    /// <summary>
    /// Resolves the configured set names. An empty list includes every set.
    /// </summary>
    /// <param name="configured">Values from <c>Seeding:ScenarioSets</c>.</param>
    public static IReadOnlySet<string> Resolve(IEnumerable<string>? configured)
    {
        var names = Normalize(configured);

        if (names.Length == 0)
        {
            return new HashSet<string>(All, StringComparer.OrdinalIgnoreCase);
        }

        var unknown = FindUnknown(names);
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException(DescribeUnknown(unknown));
        }

        return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Configured set names that are not in <see cref="All"/>, trimmed and without duplicates.</summary>
    /// <param name="configured">Values from <c>Seeding:ScenarioSets</c>.</param>
    public static IReadOnlyList<string> FindUnknown(IEnumerable<string>? configured) =>
        Normalize(configured)
            .Where(set => !All.Any(known => string.Equals(known, set, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>An error message naming <paramref name="unknown"/> and listing the known sets.</summary>
    public static string DescribeUnknown(IEnumerable<string> unknown) =>
        $"Unknown seeding scenario set(s): {string.Join(", ", unknown)}. Known sets: {string.Join(", ", All)}.";

    private static string[] Normalize(IEnumerable<string>? configured) =>
        configured?
            .Select(set => set.Trim())
            .Where(set => set.Length > 0)
            .ToArray() ?? [];

    /// <summary>Whether <paramref name="scenario"/> belongs to a resolved set.</summary>
    public static bool Includes(IReadOnlySet<string> sets, SeedScenario scenario) =>
        sets.Contains(scenario.Set);
}
