using SEBT.Portal.Core.Models.Auth;

namespace SEBT.Portal.Core.Seeding;

/// <summary>
/// Central catalog of all seed scenarios. Both DatabaseSeeder and MockHouseholdRepository
/// reference this catalog so scenario names and metadata are defined in one place.
/// </summary>
public static class SeedScenarios
{
    // Benefit-linked and id-proofing baselines
    public static readonly SeedScenario CoLoaded = new("co-loaded", UserIalLevel.IAL1plus, SeedScenarioSets.Core);
    /// <summary>Benefit-linked with SNAP/TANF on file; ID proofing not started.</summary>
    public static readonly SeedScenario CoLoadedPendingIdProofing = new("co-loaded-pending-id-proofing", UserIalLevel.None, SeedScenarioSets.BenefitMatchEdges);
    /// <summary>Benefit-linked with SNAP/TANF on file; ID proofing completed, but the linked household has zero enrolled children and zero applications.</summary>
    public static readonly SeedScenario CoLoadedNoChildren = new("co-loaded-no-children", UserIalLevel.IAL1plus, SeedScenarioSets.BenefitMatchEdges);
    /// <summary>Benefit-linked with SNAP/TANF on file and enrolled cases, but zero applications. ID proofing completed (IAL1+) so it lands on the dashboard; the "Check existing applications" CTA must stay hidden.</summary>
    public static readonly SeedScenario CoLoadedNoApplication = new("co-loaded-no-application", UserIalLevel.IAL1plus, SeedScenarioSets.BenefitMatchEdges);
    public static readonly SeedScenario Verified = new("verified", UserIalLevel.IAL1plus, SeedScenarioSets.Core);
    public static readonly SeedScenario Expired = new("expired", UserIalLevel.IAL1plus, SeedScenarioSets.Core);
    public static readonly SeedScenario Review = new("review", UserIalLevel.IAL1plus, SeedScenarioSets.Core);
    public static readonly SeedScenario SummerActive = new("summer-active", UserIalLevel.IAL1plus, SeedScenarioSets.BenefitWindow);
    public static readonly SeedScenario SummerLost = new("summer-lost", UserIalLevel.IAL1plus, SeedScenarioSets.BenefitWindow);
    /// <summary>Email local-part stays <c>dc-mixed</c> so existing QA logins keep working.</summary>
    public static readonly SeedScenario MixedEligibility = new("dc-mixed", UserIalLevel.IAL1plus, SeedScenarioSets.MixedEligibility);
    /// <summary>Email local-part stays <c>co-undeliverable</c> so existing QA logins keep working.</summary>
    public static readonly SeedScenario CardUndeliverable = new("co-undeliverable", UserIalLevel.IAL1plus, SeedScenarioSets.CardStatus);
    /// <summary>Email local-part stays <c>co-frozen</c> so existing QA logins keep working.</summary>
    public static readonly SeedScenario CardFrozen = new("co-frozen", UserIalLevel.IAL1plus, SeedScenarioSets.CardStatus);
    /// <summary>Email local-part stays <c>co-notactivated</c> so existing QA logins keep working.</summary>
    public static readonly SeedScenario CardNotActivated = new("co-notactivated", UserIalLevel.IAL1plus, SeedScenarioSets.CardStatus);
    /// <summary>Email local-part stays <c>co-deactivatedbystate</c> so existing QA logins keep working.</summary>
    public static readonly SeedScenario CardDeactivated = new("co-deactivatedbystate", UserIalLevel.IAL1plus, SeedScenarioSets.CardStatus);
    /// <summary>Email local-part stays <c>co-active</c> so existing QA logins keep working.</summary>
    public static readonly SeedScenario CardActive = new("co-active", UserIalLevel.IAL1plus, SeedScenarioSets.CardStatus);
    /// <summary>Damaged card. Local-part <c>co-damaged</c> matches its Keycloak fixture user.</summary>
    public static readonly SeedScenario CardDamaged = new("co-damaged", UserIalLevel.IAL1plus, SeedScenarioSets.CardStatus);
    /// <summary>Stolen card. Local-part <c>co-stolen</c> matches its Keycloak fixture user.</summary>
    public static readonly SeedScenario CardStolen = new("co-stolen", UserIalLevel.IAL1plus, SeedScenarioSets.CardStatus);
    /// <summary>Lost card. Local-part <c>co-lost</c> matches its Keycloak fixture user.</summary>
    public static readonly SeedScenario CardLost = new("co-lost", UserIalLevel.IAL1plus, SeedScenarioSets.CardStatus);
    /// <summary>Processed card. Local-part <c>co-processed</c> matches its Keycloak fixture user.</summary>
    public static readonly SeedScenario CardProcessed = new("co-processed", UserIalLevel.IAL1plus, SeedScenarioSets.CardStatus);
    /// <summary>Uniformly-cased names (e.g. "DELLA") beside a mixed-case one ("MacDonald"), to check frontend display casing both ways.</summary>
    public static readonly SeedScenario NameCasing = new("name-casing", UserIalLevel.IAL1plus, SeedScenarioSets.Core);

    // IAL1 scenarios
    public static readonly SeedScenario SingleChild = new("singlechild", UserIalLevel.IAL1, SeedScenarioSets.Core);
    public static readonly SeedScenario NonCoLoaded = new("non-co-loaded", UserIalLevel.IAL1, SeedScenarioSets.Core);

    /// <summary>
    /// Non-benefit-linked user with ID proofing status InProgress (mock-household seed path).
    /// Use for OTP/post-login routing tests where only Completed should skip ID proofing.
    /// </summary>
    public static readonly SeedScenario IdProofInProgress = new("id-proof-in-progress", UserIalLevel.None, SeedScenarioSets.Core);

    // Non-IAL scenarios
    public static readonly SeedScenario LargeFamily = new("largefamily", UserIalLevel.None, SeedScenarioSets.Core);
    public static readonly SeedScenario NotStarted = new("not-started", UserIalLevel.None, SeedScenarioSets.Core);
    public static readonly SeedScenario Pending = new("pending", UserIalLevel.None, SeedScenarioSets.Core);
    public static readonly SeedScenario Minimal = new("minimal", UserIalLevel.None, SeedScenarioSets.Core);
    public static readonly SeedScenario Denied = new("denied", UserIalLevel.None, SeedScenarioSets.Core);
    public static readonly SeedScenario Cancelled = new("cancelled", UserIalLevel.None, SeedScenarioSets.Core);
    public static readonly SeedScenario Unknown = new("unknown", UserIalLevel.None, SeedScenarioSets.Core);

    // Household-only scenario (not seeded as a User in the database)
    public static readonly SeedScenario MultipleApps = new("multipleapps", UserIalLevel.None, SeedScenarioSets.Core);

    // Simple scenarios (not benefit-linked, Summer EBT, active benefits)
    public static readonly SeedScenario Simple1 = new("simple1", UserIalLevel.None, SeedScenarioSets.SimpleHouseholds);
    public static readonly SeedScenario Simple2 = new("simple2", UserIalLevel.None, SeedScenarioSets.SimpleHouseholds);
    public static readonly SeedScenario Simple3 = new("simple3", UserIalLevel.None, SeedScenarioSets.SimpleHouseholds);
    public static readonly SeedScenario Simple4 = new("simple4", UserIalLevel.None, SeedScenarioSets.SimpleHouseholds);
    public static readonly SeedScenario Simple5 = new("simple5", UserIalLevel.None, SeedScenarioSets.SimpleHouseholds);
    public static readonly SeedScenario Simple6 = new("simple6", UserIalLevel.None, SeedScenarioSets.SimpleHouseholds);
    public static readonly SeedScenario Simple7 = new("simple7", UserIalLevel.None, SeedScenarioSets.SimpleHouseholds);

    /// <summary>
    /// Scenarios that are seeded as User entities in the database.
    /// </summary>
    public static readonly IReadOnlyList<SeedScenario> UserScenarios =
    [
        CoLoaded, CoLoadedPendingIdProofing, CoLoadedNoChildren, CoLoadedNoApplication, Verified, SingleChild, LargeFamily, Expired,
        NonCoLoaded, IdProofInProgress, NotStarted, Pending, Minimal, Denied,
        Review, Cancelled, Unknown, SummerActive, SummerLost,
        MixedEligibility, CardUndeliverable, CardFrozen, CardNotActivated, CardDeactivated, CardActive,
        CardDamaged, CardStolen, CardLost, CardProcessed,
        NameCasing,
        Simple1, Simple2, Simple3, Simple4, Simple5, Simple6, Simple7
    ];

    /// <summary>
    /// All scenarios including household-only entries (e.g., MultipleApps).
    /// </summary>
    public static readonly IReadOnlyList<SeedScenario> AllScenarios =
        [.. UserScenarios, MultipleApps];
}
