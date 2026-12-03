using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Bogus;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Models;
using SEBT.Portal.Core.Models.Auth;
using SEBT.Portal.Core.Seeding;
using SEBT.Portal.Core.Models.Household;
using SEBT.Portal.Core.Repositories;
using SEBT.Portal.Core.Utilities;
using SEBT.Portal.TestUtilities.Helpers;

namespace SEBT.Portal.Infrastructure.Repositories;

/// <summary>
/// Mock implementation of household repository for development and testing.
/// Returns mock data without requiring a database or external service.
/// </summary>
public class MockHouseholdRepository : IHouseholdRepository
{
    private readonly ConcurrentDictionary<string, HouseholdData> _households;
    private readonly ConcurrentDictionary<string, HouseholdData> _householdsByPhone;
    private readonly SeedingSettings _settings;
    private readonly IReadOnlySet<string> _omittedPersonaEmails;
    private readonly ILogger<MockHouseholdRepository> _logger;
    private readonly TimeProvider _timeProvider;

    public MockHouseholdRepository(
        ILogger<MockHouseholdRepository> logger,
        IOptions<SeedingSettings>? settings = null,
        TimeProvider? timeProvider = null)
    {
        _logger = logger;
        _settings = settings?.Value ?? new SeedingSettings();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _households = new ConcurrentDictionary<string, HouseholdData>();
        _householdsByPhone = new ConcurrentDictionary<string, HouseholdData>();
        _omittedPersonaEmails = SeedScenarios.AllScenarios
            .Where(scenario => !_settings.IncludesScenario(scenario))
            .Select(scenario => EmailNormalizer.Normalize(_settings.BuildEmail(scenario.Name)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        SeedMockData();
    }

    public Task<HouseholdData?> GetHouseholdByIdentifierAsync(
        HouseholdIdentifier identifier,
        PiiVisibility piiVisibility,
        UserIalLevel userIalLevel,
        Guid? portalUserId = null,
        bool includeCardService = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(piiVisibility);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(identifier.Value))
        {
            return Task.FromResult<HouseholdData?>(null);
        }

        HouseholdData? household = null;
        string? lookupValue = null;

        if (identifier.Type == PreferredHouseholdIdType.Email)
        {
            lookupValue = EmailNormalizer.Normalize(identifier.Value);
            _households.TryGetValue(lookupValue, out household);
        }
        else if (identifier.Type == PreferredHouseholdIdType.Phone)
        {
            lookupValue = NormalizePhone(identifier.Value);
            if (!string.IsNullOrEmpty(lookupValue))
            {
                _householdsByPhone.TryGetValue(lookupValue, out household);
            }
        }

        if (identifier.Type != PreferredHouseholdIdType.Email && identifier.Type != PreferredHouseholdIdType.Phone)
        {
            _logger.LogDebug(
                "Mock household lookup by {Type} not supported; only Email and Phone are keyed in mock data",
                identifier.Type);
            return Task.FromResult<HouseholdData?>(null);
        }

        if (household == null)
        {
            _logger.LogInformation("Mock household not found for identifier type {Type}", identifier.Type);
            return Task.FromResult<HouseholdData?>(null);
        }

        var result = CreateCopy(household, piiVisibility);
        _logger.LogDebug(
            "Returning mock household data for identifier type {Type}, PII visibility: Address={IncludeAddress}, Email={IncludeEmail}, Phone={IncludePhone}",
            identifier.Type,
            piiVisibility.IncludeAddress,
            piiVisibility.IncludeEmail,
            piiVisibility.IncludePhone);

        return Task.FromResult<HouseholdData?>(result);
    }

    public Task<HouseholdData?> GetHouseholdByEmailAsync(
        string email,
        PiiVisibility piiVisibility,
        UserIalLevel userIalLevel,
        Guid? portalUserId = null,
        bool includeCardService = true,
        CancellationToken cancellationToken = default)
    {
        return GetHouseholdByIdentifierAsync(
            HouseholdIdentifier.Email(email),
            piiVisibility,
            userIalLevel,
            portalUserId,
            includeCardService,
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> TryMatchCoLoadedGuardianByBenefitIdAndDobAsync(
        string benefitIdentifierIc,
        DateOnly guardianDateOfBirth,
        Guid portalUserId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(false);
    }

    /// <inheritdoc />
    public Task<HouseholdData?> GetHouseholdByBenefitIdentifierAndGuardianDobAsync(
        string guardianLoginEmail,
        string benefitIdentifierIc,
        DateOnly guardianDateOfBirth,
        PiiVisibility piiVisibility,
        UserIalLevel userIalLevel,
        Guid portalUserId,
        string? socureReferenceId = null,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<HouseholdData?>(null);
    }

    public Task UpsertHouseholdAsync(
        HouseholdData householdData,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (householdData == null)
        {
            throw new ArgumentNullException(nameof(householdData));
        }

        if (string.IsNullOrWhiteSpace(householdData.Email))
        {
            throw new ArgumentException("Email cannot be null or empty.", nameof(householdData));
        }

        var normalizedEmail = EmailNormalizer.Normalize(householdData.Email);

        // Create a defensive copy to prevent external mutations
        var fullVisibility = new PiiVisibility(IncludeAddress: true, IncludeEmail: true, IncludePhone: true);
        var copy = CreateCopy(householdData, fullVisibility);
        _households[normalizedEmail] = copy;
        IndexByPhone(copy);

        _logger.LogInformation("Mock household data updated for email {Email}", normalizedEmail);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Finds a household by identifier value (email or phone) and updates both the
    /// household-level AddressOnFile and each SummerEbtCase's MailingAddress in place.
    /// Used by the mock state address update service so that subsequent reads reflect
    /// the updated address.
    /// </summary>
    /// <returns>True if a matching household was found and updated; false otherwise.</returns>
    public bool TryUpdateAddress(string identifierValue, Address newAddress)
    {
        if (string.IsNullOrWhiteSpace(identifierValue))
        {
            return false;
        }

        var household = FindHouseholdByIdentifierValue(identifierValue);
        if (household == null)
        {
            return false;
        }

        household.AddressOnFile = new Address
        {
            StreetAddress1 = newAddress.StreetAddress1,
            StreetAddress2 = newAddress.StreetAddress2,
            City = newAddress.City,
            State = newAddress.State,
            PostalCode = newAddress.PostalCode
        };

        foreach (var summerEbtCase in household.SummerEbtCases)
        {
            summerEbtCase.MailingAddress = new Address
            {
                StreetAddress1 = newAddress.StreetAddress1,
                StreetAddress2 = newAddress.StreetAddress2,
                City = newAddress.City,
                State = newAddress.State,
                PostalCode = newAddress.PostalCode
            };
        }

        _logger.LogInformation("Mock address updated for household");
        return true;
    }

    /// <summary>
    /// Looks up a household by trying the value as an email key first, then as a phone key.
    /// Returns the original (not a copy) so callers can mutate in-place.
    /// </summary>
    private HouseholdData? FindHouseholdByIdentifierValue(string identifierValue)
    {
        var normalizedEmail = EmailNormalizer.Normalize(identifierValue);
        if (_households.TryGetValue(normalizedEmail, out var byEmail))
        {
            return byEmail;
        }

        var normalizedPhone = NormalizePhone(identifierValue);
        if (normalizedPhone != null && _householdsByPhone.TryGetValue(normalizedPhone, out var byPhone))
        {
            return byPhone;
        }

        return null;
    }

    private void SeedMockData()
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        // Benefits start a month before this repository's clock, so seeded cases are mid-season whenever it runs.
        SummerEbtCase CreateCurrentCase(
            string childFirstName,
            string childLastName,
            string eligibilityType,
            Action<SummerEbtCase>? customize = null) =>
            HouseholdFactory.CreateSummerEbtCase(
                childFirstName, childLastName, eligibilityType, customize, benefitStart: now.Date.AddDays(-30));

        // Use a fixed seed for deterministic data generation across runs
        HouseholdFactory.SetSeed(12345);

        // Scenario 1: Co-loaded user with approved application and address (ID verified)
        var coLoadedEmail = _settings.BuildEmail(SeedScenarios.CoLoaded.Name);
        var coLoaded = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SnapEbtCard;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SnapEbtCard;
                app.BenefitIssueDate = now.AddDays(-20);
                app.BenefitExpirationDate = now.AddDays(70);
                // Set specific children names for test
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Sophia", LastName = "Martinez" },
                    new Child { FirstName = "James", LastName = "Martinez" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "100 Co-Loaded Street",
                StreetAddress2 = "Suite 100",
                City = "Denver",
                State = "CO",
                PostalCode = "80201"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Sophia", "Martinez", "SNAP", c =>
                {
                    c.IssuanceType = IssuanceType.SnapEbtCard;
                    c.IsCoLoaded = true;
                    c.EbtCaseNumber = "SNAP-LINKED-001";
                    c.ApplicationStudentId = "SNAP-PERSON-LINKED-001";
                }),
                CreateCurrentCase("James", "Martinez", "TANF", c =>
                {
                    c.IssuanceType = IssuanceType.TanfEbtCard;
                    c.IsCoLoaded = true;
                    c.EbtCaseNumber = "TANF-LINKED-001";
                    c.ApplicationStudentId = "TANF-PERSON-LINKED-001";
                })
            };
        });
        coLoaded.Email = coLoadedEmail;
        coLoaded.Phone = "8185558437"; // Matches default DevelopmentPhoneOverride for mock + phone lookup in dev
        coLoaded.UserProfile = new UserProfile { FirstName = "Maria", MiddleName = "Elena", LastName = "MartinezMOCK" };
        _households[coLoadedEmail] = coLoaded;
        IndexByPhone(coLoaded);

        if (_settings.IncludesScenario(SeedScenarios.CoLoadedPendingIdProofing))
        {
            var coLoadedPendingIdProofingEmail = _settings.BuildEmail(SeedScenarios.CoLoadedPendingIdProofing.Name);
            var fullPii = new PiiVisibility(IncludeAddress: true, IncludeEmail: true, IncludePhone: true);
            var coLoadedPending = CreateCopy(coLoaded, fullPii) with
            {
                Email = coLoadedPendingIdProofingEmail,
                Phone = "8185558438",
            };
            _households[coLoadedPendingIdProofingEmail] = coLoadedPending;
            IndexByPhone(coLoadedPending);

            // Co-loaded household with zero enrolled children and zero applications —
            // matched ID proofing lands on the dashboard's empty-state alert.
            var coLoadedNoChildrenEmail = _settings.BuildEmail(SeedScenarios.CoLoadedNoChildren.Name);
            var coLoadedNoChildren = HouseholdFactory.CreateHouseholdData(h =>
            {
                h.Email = coLoadedNoChildrenEmail;
                h.Phone = "8185558439";
                h.BenefitIssuanceType = BenefitIssuanceType.SnapEbtCard;
                h.SummerEbtCases = new List<SummerEbtCase>();
                h.Applications = new List<Application>();
                h.AddressOnFile = null;
                h.UserProfile = new UserProfile
                {
                    FirstName = "Noelle",
                    MiddleName = "C",
                    LastName = "ChildlessMOCK"
                };
            });
            _households[coLoadedNoChildrenEmail] = coLoadedNoChildren;
            IndexByPhone(coLoadedNoChildren);

            // Co-loaded household with enrolled cases but ZERO applications. Lands on the
            // dashboard (ID verified, address on file) and must NOT show the "Check existing
            // applications" CTA — the applications section renders nothing at zero applications,
            // so the CTA would scroll to a missing anchor (DC-402).
            var coLoadedNoApplicationEmail = _settings.BuildEmail(SeedScenarios.CoLoadedNoApplication.Name);
            var coLoadedNoApplication = CreateCopy(coLoaded, fullPii) with
            {
                Email = coLoadedNoApplicationEmail,
                Phone = "8185558441",
                Applications = new List<Application>(),
            };
            _households[coLoadedNoApplicationEmail] = coLoadedNoApplication;
            IndexByPhone(coLoadedNoApplication);
        }

        // Scenario 2: Approved application with address (ID verified user)
        var verifiedEmail = _settings.BuildEmail(SeedScenarios.Verified.Name);
        var verified = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SnapEbtCard;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.ApplicationNumber = "APP-2025-01-100001";
                app.CaseNumber = "CASE-100001";
                app.IssuanceType = IssuanceType.SummerEbt;
                app.ApplicationDate = now.AddDays(-45);
                app.BenefitIssueDate = now.AddDays(-30);
                app.BenefitExpirationDate = now.AddDays(60);
                // Set specific children names for test
                app.Children = new List<Child>
                {
                    new Child { FirstName = "John", LastName = "Doe" },
                    new Child { FirstName = "Jane", LastName = "Doe" }
                };
            }
            // Set specific address for test
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "123 Main Street",
                StreetAddress2 = "Apt 4B",
                City = "Denver",
                State = "CO",
                PostalCode = "80202"
            };
            var appBenefitStart = SnapToWeekday(new Faker().Date.Between(
                now.AddDays(-45),
                now.AddDays(-30)));
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("John", "Doe", "Application", c =>
                {
                    c.IssuanceType = IssuanceType.SnapEbtCard;
                    c.IsCoLoaded = true;
                    c.BenefitAvailableDate = appBenefitStart;
                    c.BenefitExpirationDate = appBenefitStart.AddDays(122);
                }),
                CreateCurrentCase("Jane", "Doe", "Application", c =>
                {
                    c.IssuanceType = IssuanceType.SnapEbtCard;
                    c.IsCoLoaded = true;
                    c.BenefitAvailableDate = appBenefitStart;
                    c.BenefitExpirationDate = appBenefitStart.AddDays(122);
                })
            };
        });
        verified.Email = verifiedEmail;
        verified.Phone = "4634368526"; // Matches the Keycloak fixture user so OIDC phone lookup routes here
        verified.UserProfile = new UserProfile { FirstName = "John", MiddleName = "Robert", LastName = "DoeMOCK" };
        _households[verifiedEmail] = verified;
        IndexByPhone(verified);
        // To test CO OIDC login locally against PingOne, map your sandbox user email onto a household.
        // For local Keycloak, see docs/development/keycloak-oidc.md and docker/keycloak/sebt-realm.json.

        // Scenario 3: Pending application without address (not ID verified)
        // Note: Address should not be included for non-ID-verified users, but we set it here
        // for testing purposes (it will be filtered by GetHouseholdByEmailAsync based on includeAddress)
        var pendingEmail = _settings.BuildEmail(SeedScenarios.Pending.Name);
        var pending = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Pending, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.Unknown;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                // Set specific child name for test
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Alice", LastName = "Smith" }
                };
            }
            // Set address for testing (will be filtered based on ID verification status)
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "456 Oak Avenue",
                City = "Boulder",
                State = "CO",
                PostalCode = "80301"
            };
        });
        pending.Email = pendingEmail;
        pending.Phone = "5292254633"; // Matches the Keycloak fixture user so OIDC phone lookup routes here
        pending.UserProfile = new UserProfile { FirstName = "Jane", MiddleName = "Marie", LastName = "SmithMOCK" };
        _households[pendingEmail] = pending;
        IndexByPhone(pending);

        // Scenario 4: Denied application
        var deniedEmail = _settings.BuildEmail(SeedScenarios.Denied.Name);
        var denied = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Denied, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.Unknown;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.Children = new List<Child>(); // No children for denied
            }
        });
        denied.Email = deniedEmail;
        denied.Phone = "8153983537"; // Matches the Keycloak fixture user so OIDC phone lookup routes here
        denied.UserProfile = new UserProfile { FirstName = "Robert", MiddleName = null, LastName = "JohnsonMOCK" };
        _households[deniedEmail] = denied;
        IndexByPhone(denied);

        // Scenario 5: Under review
        var reviewEmail = _settings.BuildEmail(SeedScenarios.Review.Name);
        var review = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Unknown, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "700 14th Street NW",
                StreetAddress2 = "Unit 2",
                City = "Washington",
                State = "DC",
                PostalCode = "20005"
            };
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                // Use Bogus to generate child name
                var childFaker = new Faker<Child>()
                    .RuleFor(c => c.FirstName, f => f.Name.FirstName())
                    .RuleFor(c => c.LastName, f => f.Name.LastName());
                app.Children = childFaker.Generate(1);
            }
            var reviewChild = h.Applications.First().Children.First();
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase(reviewChild.FirstName, reviewChild.LastName, "NSLP")
            };
        });
        review.Email = reviewEmail;
        review.Phone = "7366360323"; // Matches the Keycloak fixture user so OIDC phone lookup routes here
        review.UserProfile = new UserProfile { FirstName = "Susan", MiddleName = "Lee", LastName = "WilliamsMOCK" };
        _households[reviewEmail] = review;
        IndexByPhone(review);

        // Scenario 5b: Non-co-loaded user (ID proofing in progress)
        var nonCoLoadedEmail = _settings.BuildEmail(SeedScenarios.NonCoLoaded.Name);
        var nonCoLoaded = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Pending, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Emma", LastName = "Garcia" }
                };
            }
            h.AddressOnFile = null;
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Emma", "Garcia", "TANF", c =>
                {
                    c.IssuanceType = IssuanceType.TanfEbtCard;
                })
            };
        });
        nonCoLoaded.Email = nonCoLoadedEmail;
        nonCoLoaded.Phone = "8185558439";
        nonCoLoaded.UserProfile = new UserProfile { FirstName = "Carlos", MiddleName = "Miguel", LastName = "GarciaMOCK" };
        _households[nonCoLoadedEmail] = nonCoLoaded;
        IndexByPhone(nonCoLoaded);

        var idProofInProgressEmail = _settings.BuildEmail(SeedScenarios.IdProofInProgress.Name);
        var idProofFullPii = new PiiVisibility(IncludeAddress: true, IncludeEmail: true, IncludePhone: true);
        var idProofInProgressHousehold = CreateCopy(nonCoLoaded, idProofFullPii) with
        {
            Email = idProofInProgressEmail,
            Phone = "5552223344"
        };
        _households[idProofInProgressEmail] = idProofInProgressHousehold;
        IndexByPhone(idProofInProgressHousehold);

        // Scenario 5c: Not-started user (ID proofing not started)
        var notStartedEmail = _settings.BuildEmail(SeedScenarios.NotStarted.Name);
        var notStarted = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Pending, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.TanfEbtCard;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Liam", LastName = "Anderson" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "321 Not Started Drive",
                City = "Denver",
                State = "CO",
                PostalCode = "80205"
            };
            var notStartedChild = h.Applications.First().Children.First();
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase(notStartedChild.FirstName, notStartedChild.LastName, "NSLP")
            };
        });
        notStarted.Email = notStartedEmail;
        notStarted.Phone = "8185558440";
        notStarted.UserProfile = new UserProfile { FirstName = "Jordan", MiddleName = "Lee", LastName = "AndersonMOCK" };
        _households[notStartedEmail] = notStarted;
        IndexByPhone(notStarted);

        // Scenario 6: Cancelled application
        var cancelledEmail = _settings.BuildEmail(SeedScenarios.Cancelled.Name);
        var cancelled = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Cancelled, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.Unknown;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.Children = new List<Child>(); // No children for cancelled
            }
        });
        cancelled.Email = cancelledEmail;
        cancelled.Phone = "2275083447"; // Matches the Keycloak fixture user so OIDC phone lookup routes here
        cancelled.UserProfile = new UserProfile { FirstName = "David", MiddleName = "James", LastName = "DavisMOCK" };
        _households[cancelledEmail] = cancelled;
        IndexByPhone(cancelled);

        // Scenario 7: Approved with single child
        var singleChildEmail = _settings.BuildEmail(SeedScenarios.SingleChild.Name);
        var singleChild = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-15);
                app.BenefitExpirationDate = now.AddDays(75);
                // Use Bogus to generate child name
                var childFaker = new Faker<Child>()
                    .RuleFor(c => c.FirstName, f => f.Name.FirstName())
                    .RuleFor(c => c.LastName, f => f.Name.LastName());
                app.Children = childFaker.Generate(1);
            }
            var appChild = h.Applications.First().Children.First();
            var scChildFaker = new Faker();
            var scChildFirst = scChildFaker.Name.FirstName();
            var scChildLast = scChildFaker.Name.LastName();
            var appBenefitStart = SnapToWeekday(scChildFaker.Date.Between(
                now.AddDays(-45),
                now.AddDays(-30)));
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase(scChildFirst, scChildLast, "Medicaid"),
                CreateCurrentCase(appChild.FirstName, appChild.LastName, "Application", c =>
                {
                    c.BenefitAvailableDate = appBenefitStart;
                    c.BenefitExpirationDate = appBenefitStart.AddDays(122);
                })
            };
        });
        singleChild.Email = singleChildEmail;
        singleChild.Phone = "3756299823"; // Matches the Keycloak fixture user so OIDC phone lookup routes here
        singleChild.UserProfile = new UserProfile { FirstName = "Amanda", MiddleName = "Rose", LastName = "TaylorMOCK" };
        _households[singleChildEmail] = singleChild;
        IndexByPhone(singleChild);

        // Scenario 8: Large family (multiple children)
        var largeFamilyEmail = _settings.BuildEmail(SeedScenarios.LargeFamily.Name);
        var largeFamily = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Unknown, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.TanfEbtCard;
                app.BenefitIssueDate = now.AddDays(-45);
                app.BenefitExpirationDate = now.AddDays(45);
                // Set specific children names for test
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Michael", LastName = "Brown" },
                    new Child { FirstName = "Sarah", LastName = "Brown" },
                    new Child { FirstName = "David", LastName = "Brown" },
                    new Child { FirstName = "Emily", LastName = "Brown" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "456 Large Family Lane",
                StreetAddress2 = "Unit 8",
                City = "Aurora",
                State = "CO",
                PostalCode = "80010"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Michael", "Brown", "NSLP"),
                CreateCurrentCase("Sarah", "Brown", "NSLP"),
                CreateCurrentCase("David", "Brown", "NSLP"),
                CreateCurrentCase("Emily", "Brown", "NSLP")
            };
        });
        largeFamily.Email = largeFamilyEmail;
        largeFamily.Phone = "4009878510"; // Matches the Keycloak fixture user so OIDC phone lookup routes here
        largeFamily.UserProfile = new UserProfile { FirstName = "Christopher", MiddleName = "Michael", LastName = "BrownMOCK" };
        _households[largeFamilyEmail] = largeFamily;
        IndexByPhone(largeFamily);

        // Scenario 9: Minimal data (no phone, no dates)
        var minimalEmail = _settings.BuildEmail(SeedScenarios.Minimal.Name);
        var minimal = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Pending, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.Unknown;
            h.Phone = null;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.Children = new List<Child>();
            }
        });
        minimal.Email = minimalEmail;
        minimal.UserProfile = new UserProfile { FirstName = "Alex", MiddleName = null, LastName = "JonesMOCK" };
        _households[minimalEmail] = minimal;
        IndexByPhone(minimal);

        // Scenario 10: Expired benefits
        var expiredEmail = _settings.BuildEmail(SeedScenarios.Expired.Name);
        var expired = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Unknown, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.BenefitIssueDate = now.AddDays(-120);
                app.BenefitExpirationDate = now.AddDays(-10); // Expired
                // Use Bogus to generate child name
                var childFaker = new Faker<Child>()
                    .RuleFor(c => c.FirstName, f => f.Name.FirstName())
                    .RuleFor(c => c.LastName, f => f.Name.LastName());
                app.Children = childFaker.Generate(1);
            }
            var expiredChild = h.Applications.First().Children.First();
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase(expiredChild.FirstName, expiredChild.LastName, "NSLP", c =>
                {
                    c.EbtCardStatus = CardStatus.DeactivatedByState;
                    c.BenefitAvailableDate = now.AddDays(-120);
                    c.BenefitExpirationDate = now.AddDays(-10);
                })
            };
        });
        expired.Email = expiredEmail;
        expired.Phone = "7162787546"; // Matches the Keycloak fixture user so OIDC phone lookup routes here
        expired.UserProfile = new UserProfile { FirstName = "Patricia", MiddleName = "Ann", LastName = "GarciaMOCK" };
        _households[expiredEmail] = expired;
        IndexByPhone(expired);

        // Scenario 11: Unknown status
        var unknownEmail = _settings.BuildEmail(SeedScenarios.Unknown.Name);
        var unknown = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Unknown, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.Unknown;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.Children = new List<Child>();
            }
        });
        unknown.Email = unknownEmail;
        unknown.Phone = "2158974592"; // Matches the Keycloak fixture user so OIDC phone lookup routes here
        unknown.UserProfile = new UserProfile { FirstName = "Unknown", MiddleName = null, LastName = "UserMOCK" };
        _households[unknownEmail] = unknown;
        IndexByPhone(unknown);

        // Scenario 12: Household with multiple applications (approved and pending)
        var multipleAppsEmail = _settings.BuildEmail(SeedScenarios.MultipleApps.Name);
        var multipleApps = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SnapEbtCard;
            var faker = new Faker { Random = new Randomizer(42) };
            var approvedApp = new Application
            {
                ApplicationNumber = $"APP-{now.AddDays(-30):yyyy-MM}-{faker.Random.Number(100000, 999999)}",
                CaseNumber = $"CASE-{faker.Random.Number(100000, 999999)}",
                ApplicationStatus = ApplicationStatus.Approved,
                ApplicationDate = now.AddDays(-45),
                IssuanceType = IssuanceType.SummerEbt,
                BenefitIssueDate = now.AddDays(-30),
                BenefitExpirationDate = now.AddDays(60),
                Children = new List<Child>
                {
                    new Child { FirstName = "Emma", LastName = "Wilson" },
                    new Child { FirstName = "Lucas", LastName = "Wilson" }
                }
            };

            var pendingApp = new Application
            {
                ApplicationNumber = $"APP-{now.AddDays(-10):yyyy-MM}-{faker.Random.Number(100000, 999999)}",
                ApplicationStatus = ApplicationStatus.Pending,
                ApplicationDate = now.AddDays(-12),
                Children = new List<Child>
                {
                    new Child { FirstName = "Olivia", LastName = "Wilson" }
                }
            };

            h.Applications = new List<Application> { approvedApp, pendingApp };
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "789 Multiple Apps Street",
                City = "Denver",
                State = "CO",
                PostalCode = "80203"
            };
        });
        multipleApps.Email = multipleAppsEmail;
        multipleApps.UserProfile = new UserProfile { FirstName = "Jennifer", MiddleName = "Lynn", LastName = "WilsonMOCK" };
        _households[multipleAppsEmail] = multipleApps;
        IndexByPhone(multipleApps);

        // Approved Summer EBT with an undeliverable card.
        var cardUndeliverableEmail = _settings.BuildEmail(SeedScenarios.CardUndeliverable.Name);
        var cardUndeliverable = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-20);
                app.BenefitExpirationDate = now.AddDays(70);
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Maya", LastName = "Torres" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "500 Undeliverable Way",
                City = "Denver",
                State = "CO",
                PostalCode = "80204"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Maya", "Torres", "NSLP", c =>
                {
                    c.EbtCardStatus = CardStatus.Undeliverable;
                    c.EbtCardLastFour = "5678";
                })
            };
        });
        cardUndeliverable.Email = cardUndeliverableEmail;
        cardUndeliverable.Phone = "3035551005"; // Deterministic phone so DevelopmentPhoneOverride can route to this persona in dev
        cardUndeliverable.UserProfile = new UserProfile { FirstName = "Sandra", MiddleName = "Maria", LastName = "TorresMOCK" };
        _households[cardUndeliverableEmail] = cardUndeliverable;
        IndexByPhone(cardUndeliverable);

        // Approved Summer EBT with a frozen card.
        var cardFrozenEmail = _settings.BuildEmail(SeedScenarios.CardFrozen.Name);
        var cardFrozen = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-20);
                app.BenefitExpirationDate = now.AddDays(70);
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Lucas", LastName = "Rivera" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "600 Frozen Court",
                City = "Colorado Springs",
                State = "CO",
                PostalCode = "80903"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Lucas", "Rivera", "NSLP", c =>
                {
                    c.EbtCardStatus = CardStatus.Frozen;
                    c.EbtCardLastFour = "9012";
                })
            };
        });
        cardFrozen.Email = cardFrozenEmail;
        cardFrozen.Phone = "3035551006"; // Deterministic phone so DevelopmentPhoneOverride can route to this persona in dev
        cardFrozen.UserProfile = new UserProfile { FirstName = "Miguel", MiddleName = "Angel", LastName = "RiveraMOCK" };
        _households[cardFrozenEmail] = cardFrozen;
        IndexByPhone(cardFrozen);

        // Approved Summer EBT with a card that has not been activated.
        // Tester AC: Update address visible; Request replacement hidden wherever CardReplacement.AllowedCardStatuses omits NotActivated.
        var cardNotActivatedEmail = _settings.BuildEmail(SeedScenarios.CardNotActivated.Name);
        var cardNotActivated = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-5);
                app.BenefitExpirationDate = now.AddDays(85);
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Sofia", LastName = "Morales" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "700 Not Activated Way",
                City = "Pueblo",
                State = "CO",
                PostalCode = "81001"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Sofia", "Morales", "NSLP", c =>
                {
                    c.IssuanceType = IssuanceType.SummerEbt;
                    c.EbtCardStatus = CardStatus.NotActivated;
                })
            };
        });
        cardNotActivated.Email = cardNotActivatedEmail;
        cardNotActivated.Phone = "3035551007"; // Deterministic phone so DevelopmentPhoneOverride can route to this persona in dev
        cardNotActivated.UserProfile = new UserProfile { FirstName = "Teresa", MiddleName = "Luz", LastName = "MoralesMOCK" };
        _households[cardNotActivatedEmail] = cardNotActivated;
        IndexByPhone(cardNotActivated);

        // Approved Summer EBT with a card the issuer deactivated.
        // Tester AC: Update address visible; Request replacement hidden wherever CardReplacement.AllowedCardStatuses omits DeactivatedByState.
        var cardDeactivatedEmail = _settings.BuildEmail(SeedScenarios.CardDeactivated.Name);
        var cardDeactivated = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-40);
                app.BenefitExpirationDate = now.AddDays(50);
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Diego", LastName = "Navarro" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "800 State Deactivated Ave",
                City = "Aurora",
                State = "CO",
                PostalCode = "80010"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Diego", "Navarro", "NSLP", c =>
                {
                    c.IssuanceType = IssuanceType.SummerEbt;
                    c.EbtCardStatus = CardStatus.DeactivatedByState;
                })
            };
        });
        cardDeactivated.Email = cardDeactivatedEmail;
        cardDeactivated.Phone = "3035551008"; // Deterministic phone so DevelopmentPhoneOverride can route to this persona in dev
        cardDeactivated.UserProfile = new UserProfile { FirstName = "Ana", MiddleName = "Sol", LastName = "NavarroMOCK" };
        _households[cardDeactivatedEmail] = cardDeactivated;
        IndexByPhone(cardDeactivated);

        // Active cards with mixed benefit expiration dates so DisableDaysBeforeExpiration
        // can be verified live: two children inside the cutoff, one still outside, so the
        // household replacement CTA stays visible.
        var cardActiveEmail = _settings.BuildEmail(SeedScenarios.CardActive.Name);
        var cardActive = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-25);
                app.BenefitExpirationDate = now.AddDays(65);
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Camila", LastName = "Ortiz" },
                    new Child { FirstName = "Mateo", LastName = "Ortiz" },
                    new Child { FirstName = "Sofia", LastName = "Ortiz" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "900 Active Parkway",
                City = "Boulder",
                State = "CO",
                PostalCode = "80301"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Camila", "Ortiz", "NSLP", c =>
                {
                    c.IssuanceType = IssuanceType.SummerEbt;
                    c.EbtCardStatus = CardStatus.Active;
                    c.EbtCardLastFour = "1234";
                    c.BenefitExpirationDate = now.AddDays(3);
                }),
                CreateCurrentCase("Mateo", "Ortiz", "NSLP", c =>
                {
                    c.IssuanceType = IssuanceType.SummerEbt;
                    c.EbtCardStatus = CardStatus.Active;
                    c.EbtCardLastFour = "2345";
                    c.BenefitExpirationDate = now.AddDays(4);
                }),
                CreateCurrentCase("Sofia", "Ortiz", "NSLP", c =>
                {
                    c.IssuanceType = IssuanceType.SummerEbt;
                    c.EbtCardStatus = CardStatus.Active;
                    c.EbtCardLastFour = "3456";
                    c.BenefitExpirationDate = now.AddDays(10);
                })
            };
        });
        cardActive.Email = cardActiveEmail;
        cardActive.Phone = "3035551009"; // Deterministic phone so DevelopmentPhoneOverride can route to this persona in dev
        cardActive.UserProfile = new UserProfile { FirstName = "Lorena", MiddleName = "Paz", LastName = "OrtizMOCK" };
        _households[cardActiveEmail] = cardActive;
        IndexByPhone(cardActive);

        // Approved Summer EBT with a damaged card.
        var cardDamagedEmail = _settings.BuildEmail(SeedScenarios.CardDamaged.Name);
        var cardDamaged = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-20);
                app.BenefitExpirationDate = now.AddDays(70);
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Mateo", LastName = "Vega" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "610 Damaged Drive",
                City = "Aurora",
                State = "CO",
                PostalCode = "80010"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Mateo", "Vega", "NSLP", c =>
                {
                    c.EbtCardStatus = CardStatus.Damaged;
                    c.EbtCardLastFour = "1357";
                })
            };
        });
        cardDamaged.Email = cardDamagedEmail;
        cardDamaged.Phone = "3035551010"; // Deterministic phone so DevelopmentPhoneOverride can route to this persona in dev
        cardDamaged.UserProfile = new UserProfile { FirstName = "Ana", MiddleName = "Lucia", LastName = "VegaMOCK" };
        _households[cardDamagedEmail] = cardDamaged;
        IndexByPhone(cardDamaged);

        // Approved Summer EBT with a stolen card.
        var cardStolenEmail = _settings.BuildEmail(SeedScenarios.CardStolen.Name);
        var cardStolen = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-20);
                app.BenefitExpirationDate = now.AddDays(70);
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Diego", LastName = "Cruz" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "620 Stolen Street",
                City = "Boulder",
                State = "CO",
                PostalCode = "80301"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Diego", "Cruz", "NSLP", c =>
                {
                    c.EbtCardStatus = CardStatus.Stolen;
                    c.EbtCardLastFour = "2468";
                })
            };
        });
        cardStolen.Email = cardStolenEmail;
        cardStolen.Phone = "3035551011"; // Deterministic phone so DevelopmentPhoneOverride can route to this persona in dev
        cardStolen.UserProfile = new UserProfile { FirstName = "Rafael", MiddleName = "Jose", LastName = "CruzMOCK" };
        _households[cardStolenEmail] = cardStolen;
        IndexByPhone(cardStolen);

        // Approved Summer EBT with a lost card.
        var cardLostEmail = _settings.BuildEmail(SeedScenarios.CardLost.Name);
        var cardLost = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-20);
                app.BenefitExpirationDate = now.AddDays(70);
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Camila", LastName = "Navarro" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "630 Lost Lane",
                City = "Fort Collins",
                State = "CO",
                PostalCode = "80521"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Camila", "Navarro", "NSLP", c =>
                {
                    c.EbtCardStatus = CardStatus.Lost;
                    c.EbtCardLastFour = "3579";
                })
            };
        });
        cardLost.Email = cardLostEmail;
        cardLost.Phone = "3035551012"; // Deterministic phone so DevelopmentPhoneOverride can route to this persona in dev
        cardLost.UserProfile = new UserProfile { FirstName = "Elena", MiddleName = "Rosa", LastName = "NavarroMOCK" };
        _households[cardLostEmail] = cardLost;
        IndexByPhone(cardLost);

        // Approved Summer EBT with a processed card.
        var cardProcessedEmail = _settings.BuildEmail(SeedScenarios.CardProcessed.Name);
        var cardProcessed = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-20);
                app.BenefitExpirationDate = now.AddDays(70);
                app.Children = new List<Child>
                {
                    new Child { FirstName = "Gabriel", LastName = "Salazar" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "640 Processed Place",
                City = "Lakewood",
                State = "CO",
                PostalCode = "80226"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                CreateCurrentCase("Gabriel", "Salazar", "NSLP", c =>
                {
                    c.EbtCardStatus = CardStatus.Processed;
                    c.EbtCardLastFour = "4680";
                })
            };
        });
        cardProcessed.Email = cardProcessedEmail;
        cardProcessed.Phone = "3035551013"; // Deterministic phone so DevelopmentPhoneOverride can route to this persona in dev
        cardProcessed.UserProfile = new UserProfile { FirstName = "Carmen", MiddleName = "Ines", LastName = "SalazarMOCK" };
        _households[cardProcessedEmail] = cardProcessed;
        IndexByPhone(cardProcessed);

        // Scenario: names cased as state backends supply them (CBMS sends all caps). Other personas
        // are already well-cased, so this is the only mock household that exercises display casing.
        var nameCasingEmail = _settings.BuildEmail(SeedScenarios.NameCasing.Name);
        var nameCasing = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
        {
            h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
            var app = h.Applications.FirstOrDefault();
            if (app != null)
            {
                app.IssuanceType = IssuanceType.SummerEbt;
                app.BenefitIssueDate = now.AddDays(-20);
                app.BenefitExpirationDate = now.AddDays(70);
                app.Children = new List<Child>
                {
                    new Child { FirstName = "HILDE", LastName = "MCNAMARAMOCK" },
                    new Child { FirstName = "Angus", LastName = "MacDonaldMOCK" }
                };
            }
            h.AddressOnFile = new Address
            {
                StreetAddress1 = "1200 Pennsylvania Avenue NW",
                City = "Washington",
                State = "DC",
                PostalCode = "20004"
            };
            h.SummerEbtCases = new List<SummerEbtCase>
            {
                // All caps → displays as "Hilde Mcnamaramock".
                CreateCurrentCase("HILDE", "MCNAMARAMOCK", "Medicaid", c =>
                {
                    c.IssuanceType = IssuanceType.SummerEbt;
                    c.EbtCardStatus = CardStatus.Active;
                }),
                // All lowercase → displays as "Isidro Keigwinmock".
                CreateCurrentCase("isidro", "keigwinmock", "NSLP", c =>
                {
                    c.IssuanceType = IssuanceType.SummerEbt;
                    c.EbtCardStatus = CardStatus.Lost;
                }),
                // Mixed case → displays unchanged.
                CreateCurrentCase("Angus", "MacDonaldMOCK", "NSLP", c =>
                {
                    c.IssuanceType = IssuanceType.SummerEbt;
                    c.EbtCardStatus = CardStatus.Active;
                })
            };
        });
        nameCasing.Email = nameCasingEmail;
        nameCasing.Phone = "4282461649"; // Matches the Keycloak fixture user so OIDC phone lookup routes here
        // All-caps guardian, since the dashboard headline is where mis-casing is most visible.
        nameCasing.UserProfile = new UserProfile { FirstName = "DELLA", MiddleName = "MAE", LastName = "ALDENMOCK" };
        _households[nameCasingEmail] = nameCasing;
        IndexByPhone(nameCasing);

        // Benefit-window, mixed-eligibility, and simple-household personas. Each set can be
        // selected on its own; personas outside the configured sets are removed below.
        if (_settings.IncludesScenario(SeedScenarios.SummerActive)
            || _settings.IncludesScenario(SeedScenarios.MixedEligibility)
            || _settings.IncludesScenario(SeedScenarios.Simple1))
        {
            // Scenario 13: SummerEbt household with mixed benefit expiration dates so
            // DisableDaysBeforeExpiration can be verified live: two children inside the
            // cutoff, one still outside. N=4 with remaining 3, 4, and 10 days.
            var summerActiveEmail = _settings.BuildEmail(SeedScenarios.SummerActive.Name);
            var summerActive = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
            {
                h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
                var app = h.Applications.FirstOrDefault();
                if (app != null)
                {
                    app.IssuanceType = IssuanceType.SummerEbt;
                    app.BenefitIssueDate = now.AddDays(-25);
                    app.BenefitExpirationDate = now.AddDays(65);
                    app.Children = new List<Child>
                    {
                        new Child { FirstName = "Noah", LastName = "Reyes" },
                        new Child { FirstName = "Mia", LastName = "Reyes" },
                        new Child { FirstName = "Luna", LastName = "Reyes" }
                    };
                }
                h.AddressOnFile = new Address
                {
                    StreetAddress1 = "200 Summer Avenue NW",
                    City = "Washington",
                    State = "DC",
                    PostalCode = "20001"
                };
                h.SummerEbtCases = new List<SummerEbtCase>
                {
                    CreateCurrentCase("Noah", "Reyes", "NSLP", c =>
                    {
                        c.IssuanceType = IssuanceType.SummerEbt;
                        c.BenefitExpirationDate = now.AddDays(3);
                    }),
                    CreateCurrentCase("Mia", "Reyes", "NSLP", c =>
                    {
                        c.IssuanceType = IssuanceType.SummerEbt;
                        c.BenefitExpirationDate = now.AddDays(4);
                    }),
                    CreateCurrentCase("Luna", "Reyes", "NSLP", c =>
                    {
                        c.IssuanceType = IssuanceType.SummerEbt;
                        c.BenefitExpirationDate = now.AddDays(10);
                    })
                };
            });
            summerActive.Email = summerActiveEmail;
            summerActive.UserProfile = new UserProfile { FirstName = "Elena", MiddleName = "Rosa", LastName = "Reyes" };
            _households[summerActiveEmail] = summerActive;
            IndexByPhone(summerActive);

            // Scenario 14: SummerEbt user with Lost card, eligible for card replacement where self-service rules allow Lost.
            var summerLostEmail = _settings.BuildEmail(SeedScenarios.SummerLost.Name);
            var summerLost = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
            {
                h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
                var app = h.Applications.FirstOrDefault();
                if (app != null)
                {
                    app.IssuanceType = IssuanceType.SummerEbt;
                    app.BenefitIssueDate = now.AddDays(-30);
                    app.BenefitExpirationDate = now.AddDays(60);
                    app.Children = new List<Child>
                    {
                    new Child { FirstName = "Ethan", LastName = "Park" }
                    };
                }
                h.AddressOnFile = new Address
                {
                    StreetAddress1 = "450 Elm Street NW",
                    StreetAddress2 = "Apt 2C",
                    City = "Washington",
                    State = "DC",
                    PostalCode = "20002"
                };
                h.SummerEbtCases = new List<SummerEbtCase>
                {
                    CreateCurrentCase("Ethan", "Park", "NSLP", c =>
                    {
                        c.IssuanceType = IssuanceType.SummerEbt;
                        c.EbtCardStatus = CardStatus.Lost;
                    })
                };
            });
            summerLost.Email = summerLostEmail;
            summerLost.UserProfile = new UserProfile { FirstName = "Daniel", MiddleName = "Jin", LastName = "Park" };
            _households[summerLostEmail] = summerLost;
            IndexByPhone(summerLost);

            // Mixed household: Summer EBT plus a benefit-linked SNAP case, so the co-loaded filter can be checked.
            var mixedEligibilityEmail = _settings.BuildEmail(SeedScenarios.MixedEligibility.Name);
            var mixedEligibility = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
            {
                h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
                var app = h.Applications.FirstOrDefault();
                if (app != null)
                {
                    app.IssuanceType = IssuanceType.SummerEbt;
                    app.BenefitIssueDate = now.AddDays(-20);
                    app.BenefitExpirationDate = now.AddDays(70);
                    app.Children = new List<Child>
                    {
                        new Child { FirstName = "Aiden", LastName = "Chen" },
                        new Child { FirstName = "Lily", LastName = "Chen" }
                    };
                }
                h.AddressOnFile = new Address
                {
                    StreetAddress1 = "350 Mixed Lane NW",
                    City = "Washington",
                    State = "DC",
                    PostalCode = "20003"
                };
                h.SummerEbtCases = new List<SummerEbtCase>
                {
                    CreateCurrentCase("Aiden", "Chen", "NSLP", c =>
                    {
                        c.IssuanceType = IssuanceType.SummerEbt;
                    }),
                    CreateCurrentCase("Lily", "Chen", "SNAP", c =>
                    {
                        c.IssuanceType = IssuanceType.SnapEbtCard;
                        c.IsCoLoaded = true;
                    })
                };
            });
            mixedEligibility.Email = mixedEligibilityEmail;
            mixedEligibility.UserProfile = new UserProfile { FirstName = "Wei", MiddleName = null, LastName = "ChenMOCK" };
            _households[mixedEligibilityEmail] = mixedEligibility;
            IndexByPhone(mixedEligibility);

            // Simple non-benefit-linked households with one child, Summer EBT, and active benefits.
            var simpleChildFaker = new Faker<Child>()
                .RuleFor(c => c.FirstName, f => f.Name.FirstName())
                .RuleFor(c => c.LastName, f => f.Name.LastName());

            var simpleUserFaker = new Faker();

            SeedScenario[] simpleScenarios = [SeedScenarios.Simple1, SeedScenarios.Simple2, SeedScenarios.Simple3,
                SeedScenarios.Simple4, SeedScenarios.Simple5, SeedScenarios.Simple6, SeedScenarios.Simple7];

            foreach (var simpleScenario in simpleScenarios)
            {
                var simpleEmail = _settings.BuildEmail(simpleScenario.Name);
                var simpleHousehold = HouseholdFactory.CreateHouseholdDataWithStatus(ApplicationStatus.Approved, h =>
                {
                    h.BenefitIssuanceType = BenefitIssuanceType.SummerEbt;
                    var app = h.Applications.FirstOrDefault();
                    if (app != null)
                    {
                        app.BenefitIssueDate = now.AddDays(-20);
                        app.BenefitExpirationDate = now.AddDays(122);
                        app.Children = simpleChildFaker.Generate(1);
                        var simpleChild = app.Children.First();
                        h.SummerEbtCases = new List<SummerEbtCase>
                        {
                            CreateCurrentCase(simpleChild.FirstName, simpleChild.LastName, "NSLP")
                        };
                    }
                    h.AddressOnFile = new Address
                    {
                        StreetAddress1 = simpleUserFaker.Address.StreetAddress(),
                        City = "Washington",
                        State = "DC",
                        PostalCode = "20002"
                    };
                });
                simpleHousehold.Email = simpleEmail;
                simpleHousehold.UserProfile = new UserProfile
                {
                    FirstName = simpleUserFaker.Name.FirstName(),
                    MiddleName = null,
                    LastName = simpleUserFaker.Name.LastName() + "MOCK"
                };
                _households[simpleEmail] = simpleHousehold;
                IndexByPhone(simpleHousehold);
            }
        }

        OmitDisabledScenarios();

        _logger.LogInformation("Seeded {Count} mock household records using Bogus", _households.Count);
    }

    /// <summary>
    /// Removes personas whose set is not listed in <c>Seeding:ScenarioSets</c>.
    /// Each persona is built in place; <see cref="IndexByPhone"/> has already skipped them.
    /// </summary>
    private void OmitDisabledScenarios()
    {
        foreach (var key in _households.Keys)
        {
            if (_omittedPersonaEmails.Contains(EmailNormalizer.Normalize(key)))
            {
                _households.TryRemove(key, out _);
            }
        }
    }

    /// <summary>
    /// If the given date falls on a weekend, advances it to the following Monday.
    /// </summary>
    private static DateTime SnapToWeekday(DateTime date) => date.DayOfWeek switch
    {
        DayOfWeek.Saturday => date.AddDays(2),
        DayOfWeek.Sunday => date.AddDays(1),
        _ => date
    };

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var digits = Regex.Replace(phone.Trim(), @"\D", "");

        // Resolved identifiers now arrive in E.164 (+1NNNNNNNNNN); strip the leading
        // US country code so they match the 10-digit keys the personas are seeded with.
        if (digits.Length == 11 && digits[0] == '1')
        {
            digits = digits[1..];
        }

        return string.IsNullOrEmpty(digits) ? null : digits;
    }

    private void IndexByPhone(HouseholdData household)
    {
        // An omitted persona must not displace an included one that shares its phone.
        if (household.Email != null
            && _omittedPersonaEmails.Contains(EmailNormalizer.Normalize(household.Email)))
        {
            return;
        }

        var normalized = NormalizePhone(household.Phone);
        if (!string.IsNullOrEmpty(normalized))
        {
            _householdsByPhone[normalized] = household;
        }
    }

    /// <summary>
    /// Creates a defensive copy of household data to prevent external mutations.
    /// PII fields are filtered based on the visibility flags.
    /// </summary>
    /// <param name="source">The source household data to copy.</param>
    /// <param name="piiVisibility">Which PII elements to include in the copy.</param>
    /// <returns>A new instance of HouseholdData with copied values.</returns>
    private static HouseholdData CreateCopy(HouseholdData source, PiiVisibility piiVisibility)
    {
        return source with
        {
            Email = piiVisibility.IncludeEmail ? source.Email : PiiMasker.MaskEmail(source.Email),
            Phone = piiVisibility.IncludePhone ? source.Phone : PiiMasker.MaskPhone(source.Phone),
            AddressOnFile = piiVisibility.IncludeAddress && source.AddressOnFile != null
                ? new Address
                {
                    StreetAddress1 = source.AddressOnFile.StreetAddress1,
                    StreetAddress2 = source.AddressOnFile.StreetAddress2,
                    City = source.AddressOnFile.City,
                    State = source.AddressOnFile.State,
                    PostalCode = source.AddressOnFile.PostalCode
                }
                : source.AddressOnFile != null
                    ? new Address
                    {
                        StreetAddress1 = PiiMasker.MaskStreetAddress(source.AddressOnFile.StreetAddress1, source.AddressOnFile.StreetAddress2),
                        City = source.AddressOnFile.City,
                        State = source.AddressOnFile.State,
                        PostalCode = source.AddressOnFile.PostalCode
                    }
                    : null,
            BenefitIssuanceType = source.BenefitIssuanceType,
            SummerEbtCases = source.SummerEbtCases.Select(sec => new SummerEbtCase
            {
                SummerEBTCaseID = sec.SummerEBTCaseID,
                ApplicationId = sec.ApplicationId,
                ApplicationStudentId = sec.ApplicationStudentId,
                SourceApplicationId = sec.SourceApplicationId,
                SourceChildId = sec.SourceChildId,
                ChildFirstName = sec.ChildFirstName,
                ChildLastName = sec.ChildLastName,
                ChildDateOfBirth = sec.ChildDateOfBirth,
                HouseholdType = sec.HouseholdType,
                EligibilityType = sec.EligibilityType,
                ApplicationDate = sec.ApplicationDate,
                ApplicationStatus = sec.ApplicationStatus,
                MailingAddress = sec.MailingAddress != null && piiVisibility.IncludeAddress
                    ? new Address
                    {
                        StreetAddress1 = sec.MailingAddress.StreetAddress1,
                        StreetAddress2 = sec.MailingAddress.StreetAddress2,
                        City = sec.MailingAddress.City,
                        State = sec.MailingAddress.State,
                        PostalCode = sec.MailingAddress.PostalCode
                    }
                    : null,
                EligibilitySource = sec.EligibilitySource,
                IssuanceType = sec.IssuanceType,
                IsCoLoaded = sec.IsCoLoaded,
                IsStreamlineCertified = sec.IsStreamlineCertified,
                EbtCaseNumber = sec.EbtCaseNumber,
                CaseDisplayNumber = sec.CaseDisplayNumber,
                EbtCardLastFour = sec.EbtCardLastFour,
                EbtCardStatus = sec.EbtCardStatus,
                EbtCardIssueDate = sec.EbtCardIssueDate,
                EbtCardBalance = sec.EbtCardBalance,
                BenefitAvailableDate = sec.BenefitAvailableDate,
                BenefitExpirationDate = sec.BenefitExpirationDate
            }).ToList(),
            UserProfile = source.UserProfile != null
                ? new UserProfile
                {
                    FirstName = source.UserProfile.FirstName,
                    MiddleName = source.UserProfile.MiddleName,
                    LastName = source.UserProfile.LastName
                }
                : null,
            Applications = source.Applications.Select(a => new Application
            {
                ApplicationNumber = a.ApplicationNumber,
                CaseNumber = a.CaseNumber,
                ApplicationStatus = a.ApplicationStatus,
                ApplicationDate = a.ApplicationDate,
                BenefitIssueDate = a.BenefitIssueDate,
                BenefitExpirationDate = a.BenefitExpirationDate,
                // If application-level issuance type isn't set, inherit from the
                // household-level BenefitIssuanceType (both enums share the same values)
                IssuanceType = a.IssuanceType != IssuanceType.Unknown
                    ? a.IssuanceType
                    : (IssuanceType)(int)source.BenefitIssuanceType,
                Children = a.Children.Select(c => new Child
                {
                    FirstName = c.FirstName,
                    LastName = c.LastName,
                    Status = c.Status,
                    SourceChildId = c.SourceChildId
                }).ToList()
            }).ToList()
        };
    }
}
