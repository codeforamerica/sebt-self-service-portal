using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.FeatureManagement;
using NSubstitute;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Models.Household;
using SEBT.Portal.Infrastructure.Data.Entities;
using SEBT.Portal.Infrastructure.Repositories;
using SEBT.Portal.Infrastructure.Services;
using SEBT.Portal.Infrastructure.StateConnector;
using SEBT.Portal.Tests.Unit.Repositories;
using SEBT.Portal.Tests.Unit.TestSupport;
using SEBT.Portal.UseCases.EnrollmentCheck;
using SEBT.Portal.UseCases.Household;
using IPluginEnrollmentCheckService = SEBT.Portal.StatesPlugins.Interfaces.IEnrollmentCheckService;
using PluginChildCheckResult = SEBT.Portal.StatesPlugins.Interfaces.Models.EnrollmentCheck.ChildCheckResult;
using PluginEnrollmentCheckRequest = SEBT.Portal.StatesPlugins.Interfaces.Models.EnrollmentCheck.EnrollmentCheckRequest;
using PluginEnrollmentCheckResult = SEBT.Portal.StatesPlugins.Interfaces.Models.EnrollmentCheck.EnrollmentCheckResult;
using PluginEnrollmentStatus = SEBT.Portal.StatesPlugins.Interfaces.Models.EnrollmentCheck.EnrollmentStatus;

namespace SEBT.Portal.Tests.Integration;

/// <summary>
/// Runs an Enrollment Checker check and a portal household view through the real handlers,
/// adapter, and repositories against SQL Server, then joins the two on the child id hash.
/// Only the state plugin is stubbed.
/// </summary>
/// <seealso cref="SqlServerTestFixture"/>
[Collection("SqlServer")]
[Trait("Category", "SqlServer")]
public class EnrollmentCheckHouseholdLinkSqlServerTests : IClassFixture<SqlServerTestFixture>
{
    private static readonly IdentifierHasher Hasher = new(
        Options.Create(new IdentifierHasherSettings
        {
            SecretKey = TestPortalCryptography.TestIdentifierHasherSecretKey
        }));

    private readonly SqlServerTestFixture _fixture;

    public EnrollmentCheckHouseholdLinkSqlServerTests(SqlServerTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task CheckedChild_LinksToTheUserShownThatChildsCase_AndNoOtherUser()
    {
        var checkedChildId = UniqueStateChildId();
        var otherChildId = UniqueStateChildId();
        var guardianId = await CreateUserAsync();
        var unrelatedUserId = await CreateUserAsync();

        await RunEnrollmentCheckAsync(sourceChildId: checkedChildId);
        await RecordDisplayedCaseAsync(guardianId, sourceChildId: checkedChildId);
        await RecordDisplayedCaseAsync(unrelatedUserId, sourceChildId: otherChildId);

        var linkedUserIds = await LinkedUserIdsAsync(checkedChildId);

        Assert.Equal([guardianId], linkedUserIds);
    }

    [Fact]
    public async Task CaseRecordedBeforeChildIdWasCaptured_LinksOnceTheCaseIsShownAgain()
    {
        var checkedChildId = UniqueStateChildId();
        var guardianId = await CreateUserAsync();
        var caseId = $"CWIN-{checkedChildId}";

        await RunEnrollmentCheckAsync(sourceChildId: checkedChildId);
        await RecordDisplayedCaseAsync(guardianId, sourceChildId: null, caseId);
        Assert.Empty(await LinkedUserIdsAsync(checkedChildId));

        await RecordDisplayedCaseAsync(guardianId, sourceChildId: checkedChildId, caseId);

        Assert.Equal([guardianId], await LinkedUserIdsAsync(checkedChildId));
    }

    [Fact]
    public async Task CheckWithoutAConfidentMatch_DoesNotLinkToCasesThatLackAChildId()
    {
        // UserCases stores "" for an unknown child id; an unlinkable check must not join on that.
        var guardianId = await CreateUserAsync();

        await RunEnrollmentCheckAsync(sourceChildId: null);
        await RecordDisplayedCaseAsync(guardianId, sourceChildId: null);

        await using var db = _fixture.CreateContext();
        var checksLinkedToGuardian = await db.DeidentifiedChildResults
            .Join(db.UserCases, r => r.SourceChildIdHash, uc => uc.SourceChildIdHash, (r, uc) => uc.UserId)
            .Where(userId => userId == guardianId)
            .ToListAsync();
        Assert.Empty(checksLinkedToGuardian);
    }

    // The shared fixture database outlives each test, so ids are unique to keep joins scoped to this test.
    private static string UniqueStateChildId() => Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString();

    private async Task RunEnrollmentCheckAsync(string? sourceChildId)
    {
        var plugin = Substitute.For<IPluginEnrollmentCheckService>();
        plugin.CheckEnrollmentAsync(Arg.Any<PluginEnrollmentCheckRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => new PluginEnrollmentCheckResult
            {
                Results =
                [
                    new PluginChildCheckResult
                    {
                        CheckId = call.Arg<PluginEnrollmentCheckRequest>().Children[0].CheckId,
                        FirstName = "Jane",
                        LastName = "Doe",
                        DateOfBirth = new DateOnly(2015, 3, 12),
                        Status = sourceChildId is null ? PluginEnrollmentStatus.NonMatch : PluginEnrollmentStatus.Match,
                        SourceChildId = sourceChildId
                    }
                ]
            });

        await using var db = _fixture.CreateContext();
        var handler = new CheckEnrollmentCommandHandler(
            new PluginEnrollmentCheckService(plugin),
            new EnrollmentCheckSubmissionLogger(db),
            Hasher,
            NullLogger<CheckEnrollmentCommandHandler>.Instance,
            Substitute.For<IFeatureManager>());

        var result = await handler.Handle(new CheckEnrollmentCommand
        {
            Children = [new() { FirstName = "Jane", LastName = "Doe", DateOfBirth = new DateOnly(2015, 3, 12) }],
            IpAddress = "127.0.0.1"
        });

        Assert.True(result.IsSuccess);
    }

    private async Task RecordDisplayedCaseAsync(Guid userId, string? sourceChildId, string? caseId = null)
    {
        await using var db = _fixture.CreateContext();
        var handler = new RecordDisplayedCasesCommandHandler(
            new DatabaseUserCaseRepository(db, Hasher, TestPortalCryptography.PiiSymmetricEncryption, TimeProvider.System),
            NullLogger<RecordDisplayedCasesCommandHandler>.Instance);

        var result = await handler.Handle(new RecordDisplayedCasesCommand
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId.ToString())], "Test")),
            Cases = [new SummerEbtCase { SummerEBTCaseID = caseId ?? $"CWIN-{Guid.NewGuid():N}", SourceChildId = sourceChildId }]
        });

        Assert.True(result.IsSuccess);
    }

    private async Task<List<Guid>> LinkedUserIdsAsync(string stateChildId)
    {
        var childIdHash = Hasher.Hash(stateChildId);
        await using var db = _fixture.CreateContext();
        return await db.DeidentifiedChildResults
            .Where(r => r.SourceChildIdHash == childIdHash)
            .Join(db.UserCases, r => r.SourceChildIdHash, uc => uc.SourceChildIdHash, (r, uc) => uc.UserId)
            .Distinct()
            .ToListAsync();
    }

    private async Task<Guid> CreateUserAsync()
    {
        await using var db = _fixture.CreateContext();
        var user = new UserEntity { Id = Guid.CreateVersion7() };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }
}
