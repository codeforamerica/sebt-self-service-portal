using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Models.Auth;
using SEBT.Portal.Core.Models.UserActions;
using SEBT.Portal.Core.Seeding;
using SEBT.Portal.Core.Services;
using SEBT.Portal.Infrastructure.Data;
using SEBT.Portal.Infrastructure.Data.Entities;
using SEBT.Portal.Infrastructure.Seeding.Services;
using SEBT.Portal.Infrastructure.Services;
using SEBT.Portal.Tests.Unit.Repositories;
using SEBT.Portal.Tests.Unit.TestSupport;
using UserEntityFactory = SEBT.Portal.Infrastructure.Helpers.UserFactory;

namespace SEBT.Portal.Tests.Unit.Services;

[Collection("SqlServer")]
[Trait("Category", "SqlServer")]
public class DatabaseSeederTests : IAsyncLifetime
{
    private readonly SqlServerTestFixture _fixture;
    private string _connectionString = null!;

    public DatabaseSeederTests(SqlServerTestFixture fixture)
    {
        _fixture = fixture;
    }

    // Isolated database: the seeder skips when any user exists, and cleanup deletes every user.
    public async Task InitializeAsync()
    {
        _connectionString = await _fixture.GetIsolatedDatabaseAsync(nameof(DatabaseSeederTests));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private PortalDbContext CreateContext()
    {
        return SqlServerTestFixture.CreateContext(_connectionString);
    }

    private static readonly DateTimeOffset FixedSeedTime = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    private static readonly IIdentifierHasher TestHasher = new IdentifierHasher(
        Options.Create(new IdentifierHasherSettings { SecretKey = "TestKeyMustBeAtLeast32CharactersLong!!" }));

    private DatabaseSeeder CreateSeeder(PortalDbContext context, SeedingSettings? settings = null)
    {
        var dataSeeder = new DataSeeder(
            context,
            TestHasher,
            TestPortalCryptography.PiiSymmetricEncryption,
            TestPortalCryptography.EmailLookupHasher);
        var timeProvider = new FakeTimeProvider(FixedSeedTime);
        return new DatabaseSeeder(dataSeeder, settings, timeProvider: timeProvider);
    }

    /// <summary>
    /// Cleans up the database to ensure test isolation.
    /// </summary>
    private async Task CleanupDatabaseAsync(PortalDbContext context)
    {
        // Clear change tracker first
        context.ChangeTracker.Clear();

        // Remove all data
        var allUsers = await context.Users.ToListAsync();
        var allOptIns = await context.UserOptIns.ToListAsync();

        context.UserOptIns.RemoveRange(allOptIns);
        context.Users.RemoveRange(allUsers);
        await context.SaveChangesAsync();

        // Clear change tracker again after save
        context.ChangeTracker.Clear();
    }

    [Fact]
    public async Task SeedUsersAsync_WhenDatabaseIsEmpty_ShouldCreateUsers()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);
        const int userCount = 5;

        // Act
        await seeder.SeedUsersAsync(userCount);

        // Assert
        var users = await context.Users.ToListAsync();
        Assert.Equal(userCount, users.Count);
        Assert.All(users, user => Assert.NotNull(user.Email));
    }

    [Fact]
    public async Task SeedUsersAsync_WhenUsersAlreadyExist_ShouldNotCreateUsers()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Create an existing user
        var existingUser = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = $"existing-{Guid.NewGuid()}@example.com";
        });
        context.Users.Add(existingUser);
        await context.SaveChangesAsync();

        // Act
        await seeder.SeedUsersAsync(5);

        // Assert - Should still only have 1 user
        var users = await context.Users.ToListAsync();
        Assert.Single(users);
        Assert.Equal(existingUser.Email, users[0].Email);
    }

    [Fact]
    public async Task SeedUsersAsync_WithCustomUserCount_ShouldCreateCorrectNumberOfUsers()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);
        const int userCount = 15;

        // Act
        await seeder.SeedUsersAsync(userCount);

        // Assert
        var users = await context.Users.ToListAsync();
        Assert.Equal(userCount, users.Count);
    }

    [Fact]
    public async Task SeedUsersAsync_ShouldNormalizeEmails()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Act
        await seeder.SeedUsersAsync(3);

        // Assert
        var users = await context.Users.ToListAsync();
        Assert.All(users, user =>
        {
            Assert.NotNull(user.Email);
            var plain = TestPortalCryptography.StoredEmailPlaintext(user.Email!);
            Assert.Equal(plain, plain.ToLowerInvariant());
        });
    }

    [Fact]
    public async Task SeedUsersAsync_WhenDuplicateKeyExceptionOccurs_ShouldHandleGracefully()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Create a user that might conflict (though unlikely with random emails)
        // We'll test the exception handling path by seeding twice
        await seeder.SeedUsersAsync(3);

        // Manually add a user to simulate a race condition
        var conflictingUser = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = $"conflict-{Guid.NewGuid()}@example.com";
        });
        context.Users.Add(conflictingUser);
        await context.SaveChangesAsync();

        // Clear the context and try to seed again - should skip due to existing users
        context.Dispose();
        using var newContext = CreateContext();
        var newSeeder = CreateSeeder(newContext);

        // Act - Should not throw even if there are existing users
        await newSeeder.SeedUsersAsync(3);

        // Assert - Should have skipped seeding
        var users = await newContext.Users.ToListAsync();
        Assert.True(users.Count >= 1); // At least the conflicting user
    }

    [Fact]
    public async Task SeedTestUsersAsync_WhenDatabaseIsEmpty_ShouldCreateAllTestUsers()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Act
        await seeder.SeedTestUsersAsync();

        // Assert
        var users = await context.Users.ToListAsync();
        Assert.Equal(4, users.Count);

        var emails = users.Select(u => TestPortalCryptography.StoredEmailPlaintext(u.Email!)).ToHashSet();
        Assert.Contains("co-loaded@example.com", emails);
        Assert.Contains("non-co-loaded@example.com", emails);
        Assert.Contains("not-started@example.com", emails);
    }

    [Fact]
    public async Task SeedTestUsersAsync_ShouldCreateUsersWithCorrectProperties()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Act
        await seeder.SeedTestUsersAsync();

        // Assert - Check co-loaded user
        var coLoadedUser = await context.Users
            .FirstOrDefaultAsync(u => u.EmailHash == TestPortalCryptography.FingerprintEmail("co-loaded@example.com") || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("co-loaded@example.com"));
        Assert.NotNull(coLoadedUser);
        Assert.True(coLoadedUser!.IsCoLoaded);
        Assert.Equal((int)IdProofingStatus.Completed, coLoadedUser.IdProofingStatus);
        Assert.Equal((int)UserIalLevel.IAL1plus, coLoadedUser.IalLevel);
        Assert.NotNull(coLoadedUser.CoLoadedLastUpdated);
        Assert.NotNull(coLoadedUser.IdProofingCompletedAt);

        // Check non-co-loaded user
        var nonCoLoadedUser = await context.Users
            .FirstOrDefaultAsync(u => u.EmailHash == TestPortalCryptography.FingerprintEmail("non-co-loaded@example.com") || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("non-co-loaded@example.com"));
        Assert.NotNull(nonCoLoadedUser);
        Assert.False(nonCoLoadedUser!.IsCoLoaded);
        Assert.Equal((int)IdProofingStatus.InProgress, nonCoLoadedUser.IdProofingStatus);
        Assert.Equal((int)UserIalLevel.None, nonCoLoadedUser.IalLevel);

        // Check not-started user
        var notStartedUser = await context.Users
            .FirstOrDefaultAsync(u => u.EmailHash == TestPortalCryptography.FingerprintEmail("not-started@example.com") || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("not-started@example.com"));
        Assert.NotNull(notStartedUser);
        Assert.False(notStartedUser!.IsCoLoaded);
        Assert.Equal((int)IdProofingStatus.NotStarted, notStartedUser.IdProofingStatus);
        Assert.Equal((int)UserIalLevel.None, notStartedUser.IalLevel);
    }

    [Fact]
    public async Task SeedTestUsersAsync_WhenUsersAlreadyExist_ShouldSkipExistingUsers()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Create one of the test users manually
        var existingUser = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = "co-loaded@example.com";
            e.IalLevel = (int)UserIalLevel.None;
            e.IsCoLoaded = false;
        });
        context.Users.Add(existingUser);
        await context.SaveChangesAsync();

        // Act
        await seeder.SeedTestUsersAsync();

        // Assert - Should have 4 users total (1 existing + 3 new)
        var users = await context.Users.ToListAsync();
        Assert.Equal(4, users.Count);

        // Verify the existing user wasn't modified
        var coLoadedUser = await context.Users
            .FirstOrDefaultAsync(u => u.EmailHash == TestPortalCryptography.FingerprintEmail("co-loaded@example.com") || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("co-loaded@example.com"));
        Assert.NotNull(coLoadedUser);
        Assert.False(coLoadedUser!.IsCoLoaded); // Should remain as originally set
    }

    [Fact]
    public async Task SeedTestUsersAsync_WhenAllUsersExist_ShouldNotAddAnyUsers()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Create all test users manually
        var testEmails = new[] { "co-loaded@example.com", "non-co-loaded@example.com", "not-started@example.com", "co-loaded-pending-id-proofing@example.com" };
        foreach (var email in testEmails)
        {
            var user = UserEntityFactory.CreateUserEntity(e =>
            {
                e.Email = email;
            });
            context.Users.Add(user);
        }
        await context.SaveChangesAsync();

        // Act
        await seeder.SeedTestUsersAsync();

        // Assert - Should still only have 4 users
        var users = await context.Users.ToListAsync();
        Assert.Equal(4, users.Count);
    }

    [Fact]
    public async Task SeedTestUsersAsync_WhenDuplicateKeyExceptionOccurs_ShouldHandleGracefully()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Seed once
        await seeder.SeedTestUsersAsync();

        // Clear context and seed again - should handle gracefully
        context.Dispose();
        using var newContext = CreateContext();
        var newSeeder = CreateSeeder(newContext);

        // Act - Should not throw
        await newSeeder.SeedTestUsersAsync();

        // Assert - Should still have 4 users (no duplicates)
        var users = await newContext.Users.ToListAsync();
        Assert.Equal(4, users.Count);
    }

    [Fact]
    public async Task SeedTestUsers_WhenDatabaseIsEmpty_ShouldCreateAllTestUsers()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Act
        await seeder.SeedTestUsersAsync();

        // Assert
        var users = await context.Users.ToListAsync();
        Assert.Equal(4, users.Count);

        var emails = users.Select(u => TestPortalCryptography.StoredEmailPlaintext(u.Email!)).ToHashSet();
        Assert.Contains("co-loaded@example.com", emails);
        Assert.Contains("non-co-loaded@example.com", emails);
        Assert.Contains("not-started@example.com", emails);

        // Verify Phone/SnapId/TanfId stored as plaintext; SSN stored as hash
        var coLoaded = users.First(u => u.EmailHash == TestPortalCryptography.FingerprintEmail("co-loaded@example.com") || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("co-loaded@example.com"));
        Assert.Equal("8185558439", TestPortalCryptography.PiiSymmetricEncryption.DecryptOrPassThroughLegacy(coLoaded.Phone!));
        Assert.Equal("SNAP-LINKED-001", TestPortalCryptography.PiiSymmetricEncryption.DecryptOrPassThroughLegacy(coLoaded.SnapId!));
        Assert.Equal("TANF-LINKED-001", TestPortalCryptography.PiiSymmetricEncryption.DecryptOrPassThroughLegacy(coLoaded.TanfId!));
        Assert.NotNull(coLoaded.Ssn);
        Assert.Equal(64, coLoaded.Ssn!.Length);
        Assert.NotEqual("123456789", coLoaded.Ssn);

        var nonCoLoaded = users.First(u => u.EmailHash == TestPortalCryptography.FingerprintEmail("non-co-loaded@example.com") || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("non-co-loaded@example.com"));
        Assert.Equal("5555551234", TestPortalCryptography.PiiSymmetricEncryption.DecryptOrPassThroughLegacy(nonCoLoaded.Phone!));
        Assert.Equal("SNAP-NCO-001", TestPortalCryptography.PiiSymmetricEncryption.DecryptOrPassThroughLegacy(nonCoLoaded.SnapId!));
    }

    [Fact]
    public async Task SeedTestUsers_WhenUsersAlreadyExist_ShouldSkipExistingUsers()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Create one of the test users manually
        var existingUser = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = "co-loaded@example.com";
        });
        context.Users.Add(existingUser);
        await context.SaveChangesAsync();

        // Act
        await seeder.SeedTestUsersAsync();

        // Assert - Should have 4 users total (1 existing + 3 new)
        var users = await context.Users.ToListAsync();
        Assert.Equal(4, users.Count);
    }

    [Fact]
    public async Task SeedTestUsers_WhenDuplicateKeyExceptionOccurs_ShouldHandleGracefully()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Seed once
        await seeder.SeedTestUsersAsync();

        // Clear context and seed again
        context.Dispose();
        using var newContext = CreateContext();
        var newSeeder = CreateSeeder(newContext);

        // Act - Should not throw
        await newSeeder.SeedTestUsersAsync();

        // Assert - Should still have 4 users
        var users = await newContext.Users.ToListAsync();
        Assert.Equal(4, users.Count);
    }

    [Fact]
    public async Task ClearSeededDataAsync_WhenSeededUsersExist_ShouldDeleteOnlySeededUsers()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Seed test users
        await seeder.SeedTestUsersAsync();

        // Add a production user (not @example.com)
        var productionUser = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = "production@real-domain.com";
        });
        context.Users.Add(productionUser);
        await context.SaveChangesAsync();

        // Act
        await seeder.ClearSeededDataAsync();

        // Assert - Only production user should remain
        var users = await context.Users.ToListAsync();
        Assert.Single(users);
        Assert.Equal("production@real-domain.com", users[0].Email);
    }

    [Fact]
    public async Task ClearSeededDataAsync_WhenNoSeededUsersExist_ShouldNotThrow()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Add a production user
        var productionUser = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = "production@real-domain.com";
        });
        context.Users.Add(productionUser);
        await context.SaveChangesAsync();

        // Act
        await seeder.ClearSeededDataAsync();

        // Assert - Production user should still exist
        var users = await context.Users.ToListAsync();
        Assert.Single(users);
        Assert.Equal("production@real-domain.com", users[0].Email);
    }

    [Fact]
    public async Task ClearSeededDataAsync_ShouldDeleteRelatedOptIns()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Seed test users
        await seeder.SeedTestUsersAsync();

        // Add production user (should not be deleted by ClearSeededDataAsync)
        var productionUser = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = "production@real-domain.com";
        });
        context.Users.Add(productionUser);

        // Add opt-ins for seeded users
        var optIn1 = new UserOptInEntity
        {
            Email = "co-loaded@example.com",
            EmailOptIn = true,
            DobOptIn = false
        };
        var optIn2 = new UserOptInEntity
        {
            Email = "non-co-loaded@example.com",
            EmailOptIn = false,
            DobOptIn = true
        };
        context.UserOptIns.AddRange(optIn1, optIn2);

        // Add opt-in for production user
        var productionOptIn = new UserOptInEntity
        {
            Email = "production@real-domain.com",
            EmailOptIn = true,
            DobOptIn = true
        };
        context.UserOptIns.Add(productionOptIn);
        await context.SaveChangesAsync();

        // Act
        await seeder.ClearSeededDataAsync();

        // Assert - Only production opt-in should remain
        var optIns = await context.UserOptIns.ToListAsync();
        Assert.Single(optIns);
        Assert.Equal("production@real-domain.com", optIns[0].Email);

        // Verify seeded users were deleted, production user remains
        var users = await context.Users.ToListAsync();
        Assert.Single(users);
        Assert.Equal("production@real-domain.com", users[0].Email);
    }

    [Fact]
    public async Task ClearSeededDataAsync_ShouldCascadeDeleteCardReplacementRequestsAndUserActions()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);
        await seeder.SeedTestUsersAsync();

        var seededUser = await context.Users.FirstAsync();
        var retainedUser = UserEntityFactory.CreateUserEntity();
        context.Users.Add(retainedUser);
        foreach (var owner in new[] { seededUser, retainedUser })
        {
            context.CardReplacementRequests.Add(new CardReplacementRequestEntity
            {
                HouseholdIdentifierHash = new string('a', 64),
                CaseIdHash = new string('b', 64),
                RequestedAt = DateTime.UtcNow,
                RequestedByUserId = owner.Id
            });
            context.UserActions.Add(new UserActionEntity
            {
                UserId = owner.Id,
                Action = UserActionType.RequestCardReplacement,
                Outcome = UserActionOutcome.Succeeded,
                CaseId = "ciphertext",
                CaseIdHash = new string('b', 64)
            });
        }
        await context.SaveChangesAsync();

        // Act
        await seeder.ClearSeededDataAsync();

        // Assert - only the retained user's rows remain
        context.ChangeTracker.Clear();
        var requests = await context.CardReplacementRequests.ToListAsync();
        Assert.Equal(retainedUser.Id, Assert.Single(requests).RequestedByUserId);
        var actions = await context.UserActions.ToListAsync();
        Assert.Equal(retainedUser.Id, Assert.Single(actions).UserId);
    }

    [Fact]
    public async Task ClearAllUserDataAsync_ShouldDeleteOidcAdoptedUsersAndTheirCooldownAndActions()
    {
        // Arrange - an OIDC-adopted user has no email, only an identity provider id
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);
        await seeder.SeedTestUsersAsync();

        var adoptedUser = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = null;
            e.EmailHash = null;
            e.IdentityProviderUserId = "keycloak-subject-1";
        });
        context.Users.Add(adoptedUser);
        context.CardReplacementRequests.Add(new CardReplacementRequestEntity
        {
            HouseholdIdentifierHash = new string('a', 64),
            CaseIdHash = new string('b', 64),
            RequestedAt = DateTime.UtcNow,
            RequestedByUserId = adoptedUser.Id
        });
        context.UserActions.Add(new UserActionEntity
        {
            UserId = adoptedUser.Id,
            Action = UserActionType.RequestCardReplacement,
            Outcome = UserActionOutcome.Succeeded,
            CaseId = "ciphertext",
            CaseIdHash = new string('b', 64)
        });
        context.UserOptIns.Add(new UserOptInEntity { Email = "unrelated-optin", EmailOptIn = true, DobOptIn = false });
        await context.SaveChangesAsync();

        // Act
        await seeder.ClearAllUserDataAsync();

        // Assert
        context.ChangeTracker.Clear();
        Assert.Empty(await context.Users.ToListAsync());
        Assert.Empty(await context.UserOptIns.ToListAsync());
        Assert.Empty(await context.CardReplacementRequests.ToListAsync());
        Assert.Empty(await context.UserActions.ToListAsync());
    }

    [Fact]
    public async Task ClearSeededDataAsync_WhenEmptyDatabase_ShouldNotThrow()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Act & Assert - Should not throw
        await seeder.ClearSeededDataAsync();

        var users = await context.Users.ToListAsync();
        Assert.Empty(users);
    }

    [Fact]
    public async Task ClearSeededDataAsync_ShouldOnlyDeleteKnownScenarioEmails()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Create users matching known scenario names
        var seededUser1 = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = "co-loaded@example.com";
        });
        var seededUser2 = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = "verified@example.com";
        });
        // Create users that don't match any scenario name
        var productionUser1 = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = "user1@production.com";
        });
        var nonScenarioUser = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = "random@example.com";
        });
        context.Users.AddRange(seededUser1, seededUser2, productionUser1, nonScenarioUser);
        await context.SaveChangesAsync();

        // Act
        await seeder.ClearSeededDataAsync();

        // Assert - Only non-scenario users should remain
        var users = await context.Users.ToListAsync();
        Assert.Equal(2, users.Count);
        var emails = users.Select(u => TestPortalCryptography.StoredEmailPlaintext(u.Email!)).ToHashSet();
        Assert.Contains("user1@production.com", emails);
        Assert.Contains("random@example.com", emails);
        Assert.DoesNotContain("co-loaded@example.com", emails);
        Assert.DoesNotContain("verified@example.com", emails);
    }

    [Fact]
    public async Task ClearSeededDataAsync_WhenScenarioSetsNarrowed_DeletesPersonasFromOmittedSets()
    {
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var settings = new SeedingSettings
        {
            EmailPattern = "{0}@example.com",
            ScenarioSets = [SeedScenarioSets.Core],
        };
        var seeder = CreateSeeder(context, settings);

        context.Users.AddRange(
            UserEntityFactory.CreateUserEntity(e => e.Email = "co-loaded@example.com"),
            UserEntityFactory.CreateUserEntity(e => e.Email = "summer-active@example.com"),
            UserEntityFactory.CreateUserEntity(e => e.Email = "co-frozen@example.com"));
        await context.SaveChangesAsync();

        await seeder.ClearSeededDataAsync();

        Assert.Empty(await context.Users.ToListAsync());
    }

    [Fact]
    public async Task SeedUsersAsync_ShouldCreateUsersWithValidData()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Act
        await seeder.SeedUsersAsync(3);

        // Assert - Verify users have valid data
        var users = await context.Users.ToListAsync();
        Assert.Equal(3, users.Count);

        foreach (var user in users)
        {
            Assert.NotNull(user.Email);
            Assert.NotEmpty(user.Email!);
            var plainEmail = TestPortalCryptography.StoredEmailPlaintext(user.Email!);
            Assert.Contains("@", plainEmail);
            Assert.InRange(user.IalLevel, 0, 3); // Valid UserIalLevel range
            Assert.NotEqual(default(DateTime), user.CreatedAt);
            Assert.NotEqual(default(DateTime), user.UpdatedAt);
        }
    }

    [Fact]
    public async Task SeedTestUsersAsync_ShouldNormalizeEmailsToLowercase()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Act
        await seeder.SeedTestUsersAsync();

        // Assert - All emails should be lowercase
        var users = await context.Users.ToListAsync();
        Assert.All(users, user =>
        {
            Assert.NotNull(user.Email);
            var plain = TestPortalCryptography.StoredEmailPlaintext(user.Email!);
            Assert.Equal(plain, plain.ToLowerInvariant());
        });
    }

    [Fact]
    public async Task SeedTestUsers_ShouldNormalizeEmailsToLowercase()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var seeder = CreateSeeder(context);

        // Act
        await seeder.SeedTestUsersAsync();

        // Assert - All emails should be lowercase
        var users = await context.Users.ToListAsync();
        Assert.All(users, user =>
        {
            Assert.NotNull(user.Email);
            var plain = TestPortalCryptography.StoredEmailPlaintext(user.Email!);
            Assert.Equal(plain, plain.ToLowerInvariant());
        });
    }

    [Fact]
    public async Task SeedTestUsersAsync_WithCustomEmailPattern_ShouldCreateUsersWithConfiguredEmails()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var settings = new SeedingSettings { EmailPattern = "sebt.dc+{0}@codeforamerica.org" };
        var seeder = CreateSeeder(context, settings);

        // Act
        await seeder.SeedTestUsersAsync();

        // Assert - 4 from custom pattern
        var users = await context.Users.ToListAsync();
        Assert.Equal(4, users.Count);

        var emails = users.Select(u => TestPortalCryptography.StoredEmailPlaintext(u.Email!)).ToHashSet();
        Assert.Contains("sebt.dc+co-loaded@codeforamerica.org", emails);
        Assert.Contains("sebt.dc+non-co-loaded@codeforamerica.org", emails);
        Assert.Contains("sebt.dc+not-started@codeforamerica.org", emails);

        // Verify co-loaded user still has correct properties
        var coLoadedUser = await context.Users
            .FirstOrDefaultAsync(u => u.EmailHash == TestPortalCryptography.FingerprintEmail("sebt.dc+co-loaded@codeforamerica.org") || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("sebt.dc+co-loaded@codeforamerica.org"));
        Assert.NotNull(coLoadedUser);
        Assert.True(coLoadedUser!.IsCoLoaded);
        Assert.Equal((int)IdProofingStatus.Completed, coLoadedUser.IdProofingStatus);
        Assert.Equal((int)UserIalLevel.IAL1plus, coLoadedUser.IalLevel);
    }

    [Fact]
    public async Task SeedTestUsersAsync_WithCustomEmailPattern_MockHouseholdData_ShouldCreateUsersWithConfiguredEmails()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var settings = new SeedingSettings
        {
            EmailPattern = "sebt.co+{0}@codeforamerica.org",
            ScenarioSets = [SeedScenarioSets.Core, SeedScenarioSets.CardStatus],
        };
        var seeder = CreateSeeder(context, settings);

        // Act
        await seeder.SeedTestUsersAsync(useMockHouseholdData: true);

        // Assert
        var users = await context.Users.ToListAsync();
        // 15 core personas + 9 card-status personas.
        Assert.Equal(24, users.Count);

        var emails = users.Select(u => TestPortalCryptography.StoredEmailPlaintext(u.Email!)).ToHashSet();
        Assert.Contains("sebt.co+co-loaded@codeforamerica.org", emails);
        Assert.Contains("sebt.co+verified@codeforamerica.org", emails);
        Assert.Contains("sebt.co+singlechild@codeforamerica.org", emails);
        Assert.Contains("sebt.co+pending@codeforamerica.org", emails);
        Assert.Contains("sebt.co+co-undeliverable@codeforamerica.org", emails);
        Assert.Contains("sebt.co+co-frozen@codeforamerica.org", emails);
        Assert.Contains("sebt.co+co-notactivated@codeforamerica.org", emails);
        Assert.Contains("sebt.co+co-deactivatedbystate@codeforamerica.org", emails);
        Assert.Contains("sebt.co+co-active@codeforamerica.org", emails);
        Assert.Contains("sebt.co+co-damaged@codeforamerica.org", emails);
        Assert.Contains("sebt.co+co-stolen@codeforamerica.org", emails);
        Assert.Contains("sebt.co+co-lost@codeforamerica.org", emails);
        Assert.Contains("sebt.co+co-processed@codeforamerica.org", emails);
        Assert.Contains("sebt.co+name-casing@codeforamerica.org", emails);
        Assert.DoesNotContain("sebt.co+summer-active@codeforamerica.org", emails);
        Assert.DoesNotContain("sebt.co+dc-mixed@codeforamerica.org", emails);
    }

    [Fact]
    public async Task SeedTestUsersAsync_WithMockHouseholdData_IdProofInProgressUser_HasInProgressStatus()
    {
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var settings = new SeedingSettings { EmailPattern = "{0}@example.com" };
        var seeder = CreateSeeder(context, settings);

        await seeder.SeedTestUsersAsync(useMockHouseholdData: true);

        var user = await context.Users
            .SingleOrDefaultAsync(u => u.EmailHash == TestPortalCryptography.FingerprintEmail("id-proof-in-progress@example.com") || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("id-proof-in-progress@example.com"));
        Assert.NotNull(user);
        Assert.False(user!.IsCoLoaded);
        Assert.Equal((int)IdProofingStatus.InProgress, user.IdProofingStatus);
        Assert.Equal((int)UserIalLevel.None, user.IalLevel);
        Assert.Null(user.IdProofingCompletedAt);
    }

    [Fact]
    public async Task SeedTestUsersAsync_WithMockHouseholdData_ShouldSeedCoLoadedPendingIdProofingUser()
    {
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var settings = new SeedingSettings { EmailPattern = "{0}@example.com" };
        var seeder = CreateSeeder(context, settings);

        await seeder.SeedTestUsersAsync(useMockHouseholdData: true);

        var users = await context.Users.ToListAsync();
        Assert.Equal(SeedScenarios.UserScenarios.Count, users.Count);
        var pending = await context.Users
            .SingleOrDefaultAsync(u => u.EmailHash == TestPortalCryptography.FingerprintEmail("co-loaded-pending-id-proofing@example.com") || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("co-loaded-pending-id-proofing@example.com"));
        Assert.NotNull(pending);
        Assert.False(pending!.IsCoLoaded);
        Assert.Equal((int)IdProofingStatus.NotStarted, pending.IdProofingStatus);
        Assert.Equal((int)UserIalLevel.None, pending.IalLevel);
        Assert.Null(pending.IdProofingCompletedAt);
        Assert.Equal("8185558438", TestPortalCryptography.PiiSymmetricEncryption.DecryptOrPassThroughLegacy(pending.Phone!));
        Assert.Equal("87654321", TestPortalCryptography.PiiSymmetricEncryption.DecryptOrPassThroughLegacy(pending.SnapId!));
        Assert.Equal("87654322", TestPortalCryptography.PiiSymmetricEncryption.DecryptOrPassThroughLegacy(pending.TanfId!));
    }

    [Fact]
    public async Task ReseedUserScenarioAsync_WhenPendingUserWasMutated_RestoresPendingSeedState()
    {
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var settings = new SeedingSettings { EmailPattern = "{0}@example.com" };
        var seeder = CreateSeeder(context, settings);

        await seeder.SeedTestUsersAsync(useMockHouseholdData: true);

        var pending = await context.Users
            .SingleAsync(u =>
                u.EmailHash == TestPortalCryptography.FingerprintEmail("co-loaded-pending-id-proofing@example.com")
                || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("co-loaded-pending-id-proofing@example.com"));
        pending.IdProofingStatus = (int)IdProofingStatus.Completed;
        pending.IalLevel = (int)UserIalLevel.IAL1plus;
        pending.IsCoLoaded = true;
        pending.IdProofingCompletedAt = FixedSeedTime.UtcDateTime;
        pending.IdProofingAttemptCount = 2;
        await context.SaveChangesAsync();

        await seeder.ReseedUserScenarioAsync(
            SeedScenarios.CoLoadedPendingIdProofing.Name,
            useMockHouseholdData: true);

        var restored = await context.Users
            .SingleAsync(u =>
                u.EmailHash == TestPortalCryptography.FingerprintEmail("co-loaded-pending-id-proofing@example.com")
                || u.EmailHash == null && u.Email == TestPortalCryptography.NormalizeEmailStrict("co-loaded-pending-id-proofing@example.com"));
        Assert.False(restored.IsCoLoaded);
        Assert.Equal((int)IdProofingStatus.NotStarted, restored.IdProofingStatus);
        Assert.Equal((int)UserIalLevel.None, restored.IalLevel);
        Assert.Null(restored.IdProofingCompletedAt);
        Assert.Equal(0, restored.IdProofingAttemptCount);
        Assert.Equal("87654321", TestPortalCryptography.PiiSymmetricEncryption.DecryptOrPassThroughLegacy(restored.SnapId!));
        Assert.Equal("87654322", TestPortalCryptography.PiiSymmetricEncryption.DecryptOrPassThroughLegacy(restored.TanfId!));
    }

    [Fact]
    public async Task ReseedUserScenarioAsync_WhenScenarioUnknown_ThrowsArgumentException()
    {
        using var context = CreateContext();
        var seeder = CreateSeeder(context);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            seeder.ReseedUserScenarioAsync("not-a-real-scenario", useMockHouseholdData: true));
    }

    [Fact]
    public async Task SeedTestUsersAsync_WithMockHouseholdData_NoIal0Or1UserHasIdProofingCompletedAt()
    {
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var settings = new SeedingSettings { EmailPattern = "{0}@example.com" };
        var seeder = CreateSeeder(context, settings);

        await seeder.SeedTestUsersAsync(useMockHouseholdData: true);

        var users = await context.Users.ToListAsync();
        var invalid = users
            .Where(u =>
                (u.IalLevel == (int)UserIalLevel.None || u.IalLevel == (int)UserIalLevel.IAL1) &&
                u.IdProofingCompletedAt != null)
            .Select(u => TestPortalCryptography.StoredEmailPlaintext(u.Email!))
            .ToList();
        Assert.Empty(invalid);
    }

    [Fact]
    public async Task ClearSeededDataAsync_WithCustomEmailPattern_ShouldDeleteConfiguredEmails()
    {
        // Arrange
        using var context = CreateContext();
        await CleanupDatabaseAsync(context);
        var settings = new SeedingSettings { EmailPattern = "sebt.dc+{0}@codeforamerica.org" };
        var seeder = CreateSeeder(context, settings);

        // Seed with custom pattern
        await seeder.SeedTestUsersAsync();

        // Add a user that doesn't match the pattern
        var otherUser = UserEntityFactory.CreateUserEntity(e =>
        {
            e.Email = "real-user@codeforamerica.org";
        });
        context.Users.Add(otherUser);
        await context.SaveChangesAsync();

        // Act
        await seeder.ClearSeededDataAsync();

        // Assert - Only the non-scenario user should remain
        var users = await context.Users.ToListAsync();
        Assert.Single(users);
        Assert.Equal("real-user@codeforamerica.org", users[0].Email);
    }
}
