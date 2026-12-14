using System.Security.Claims;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Models;
using SEBT.Portal.Core.Models.AddressUpdate;
using SEBT.Portal.Core.Models.Auth;
using SEBT.Portal.Core.Models.Household;
using SEBT.Portal.Core.Models.UserActions;
using SEBT.Portal.Core.Repositories;
using SEBT.Portal.Core.Services;
using SEBT.Portal.Core.Utilities;
using SEBT.Portal.Infrastructure.Services;
using SEBT.Portal.Kernel;
using SEBT.Portal.Kernel.Results;
using SEBT.Portal.UseCases.Household;
using IStateAddressUpdateService = SEBT.Portal.Core.StateConnector.IStateAddressUpdateService;
using AddressUpdateRequest = SEBT.Portal.Core.StateConnector.AddressUpdateRequest;
using AddressUpdateResult = SEBT.Portal.Core.StateConnector.AddressUpdateResult;
using HouseholdData = SEBT.Portal.Core.Models.Household.HouseholdData;

namespace SEBT.Portal.Tests.Unit.UseCases.Household;

public class UpdateAddressCommandHandlerTests
{
    private readonly IValidator<UpdateAddressCommand> _validator =
        new DataAnnotationsValidator<UpdateAddressCommand>(null!);
    private readonly IHouseholdIdentifierResolver _resolver =
        Substitute.For<IHouseholdIdentifierResolver>();
    private readonly IAddressVerificationService _addressVerificationService = Substitute.For<IAddressVerificationService>();
    private readonly IAddressValidationService _addressValidationService = Substitute.For<IAddressValidationService>();
    private readonly IHouseholdRepository _householdRepository =
        Substitute.For<IHouseholdRepository>();
    private readonly IPiiVisibilityService _piiVisibilityService =
        Substitute.For<IPiiVisibilityService>();
    private readonly IStateAddressUpdateService _stateAddressUpdateService =
        Substitute.For<IStateAddressUpdateService>();
    private readonly IIdProofingService _idProofingService =
        Substitute.For<IIdProofingService>();
    private readonly ISelfServiceEvaluator _selfServiceEvaluator =
        Substitute.For<ISelfServiceEvaluator>();
    private readonly IUserActionRepository _userActionRepository =
        Substitute.For<IUserActionRepository>();
    private readonly ILogger<UpdateAddressCommandHandler> _logger =
        Substitute.For<ILogger<UpdateAddressCommandHandler>>();
    private static readonly Guid TestUserId = Guid.CreateVersion7();

    public UpdateAddressCommandHandlerTests()
    {
        // Default: address validation passes, state connector succeeds, PII visibility minimal
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = new Address
                        {
                            StreetAddress1 = "123 Main St NW",
                            City = "Washington",
                            State = "District of Columbia",
                            PostalCode = "20001"
                        },
                        WasCorrected = false,
                        IsGeneralDelivery = false
                    })));
        _addressValidationService.ValidateAsync(Arg.Any<Address>(), Arg.Any<CancellationToken>())
            .Returns(AddressValidationResult.Valid());
        _stateAddressUpdateService.UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>())
            .Returns(AddressUpdateResult.Success());
        _piiVisibilityService.GetVisibility(Arg.Any<UserIalLevel>())
            .Returns(new PiiVisibility(false, false, false));
        // Default: IAL gate passes (no elevated requirement)
        _idProofingService.Evaluate(
            Arg.Any<ProtectedResource>(), Arg.Any<ProtectedAction>(),
            Arg.Any<UserIalLevel>(), Arg.Any<IReadOnlyList<SummerEbtCase>>())
            .Returns(new IdProofingDecision(IsAllowed: true, RequiredLevel: UserIalLevel.None));
        // Default: self-service rules allow address update
        _selfServiceEvaluator.EvaluateHousehold(Arg.Any<IReadOnlyList<SummerEbtCase>>())
            .Returns(new AllowedActions { CanUpdateAddress = true, CanRequestReplacementCard = true });
    }

    private UpdateAddressCommandHandler CreateHandler() =>
        new(_validator, _addressVerificationService, _addressValidationService, _resolver, _householdRepository,
            _piiVisibilityService, _idProofingService, _selfServiceEvaluator, _stateAddressUpdateService,
            _userActionRepository, _logger);

    private static ClaimsPrincipal CreateUser(string email)
    {
        var claims = new List<Claim> { new(ClaimTypes.Email, email), new("sub", TestUserId.ToString()) };
        var identity = new ClaimsIdentity(claims, "Test");
        return new ClaimsPrincipal(identity);
    }

    private static UpdateAddressCommand CreateValidCommand(ClaimsPrincipal? user = null) =>
        new()
        {
            User = user ?? CreateUser("user@example.com"),
            StreetAddress1 = "123 Main St NW",
            City = "Washington",
            State = "District of Columbia",
            PostalCode = "20001"
        };

    private void SetupResolverReturnsEmail(string email = "user@example.com")
    {
        _resolver.ResolveAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
            .Returns(HouseholdIdentifier.Email(EmailNormalizer.Normalize(email)));
    }

    private void SetupHouseholdWithCases(params SummerEbtCase[] cases)
    {
        _householdRepository.GetHouseholdByIdentifierAsync(
                Arg.Any<HouseholdIdentifier>(), Arg.Any<PiiVisibility>(),
                Arg.Any<UserIalLevel>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new HouseholdData { SummerEbtCases = cases.ToList() });
    }

    private void SetupHouseholdWithBenefitType(BenefitIssuanceType benefitType)
    {
        _householdRepository.GetHouseholdByIdentifierAsync(
                Arg.Any<HouseholdIdentifier>(), Arg.Any<PiiVisibility>(),
                Arg.Any<UserIalLevel>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new HouseholdData { BenefitIssuanceType = benefitType });
    }

    [Fact]
    public async Task Handle_ReturnsValidationFailed_WhenStreetAddressIsMissing()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "",
            City = "Washington",
            State = "District of Columbia",
            PostalCode = "20001"
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<ValidationFailedResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_ReturnsValidationFailed_WhenCityIsMissing()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "123 Main St NW",
            City = "",
            State = "District of Columbia",
            PostalCode = "20001"
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<ValidationFailedResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_ReturnsValidationFailed_WhenStreetAddressIsWhitespaceOnly()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "   ",
            City = "Washington",
            State = "District of Columbia",
            PostalCode = "20001"
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<ValidationFailedResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_ReturnsValidationFailed_WhenCityIsWhitespaceOnly()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "123 Main St NW",
            City = "   ",
            State = "District of Columbia",
            PostalCode = "20001"
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<ValidationFailedResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_ReturnsValidationFailed_WhenStateIsWhitespaceOnly()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "123 Main St NW",
            City = "Washington",
            State = "   ",
            PostalCode = "20001"
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<ValidationFailedResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_ReturnsValidationFailed_WhenPostalCodeIsInvalid()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "123 Main St NW",
            City = "Washington",
            State = "District of Columbia",
            PostalCode = "ABCDE"
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<ValidationFailedResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_AcceptsNineDigitZipCode()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "123 Main St NW",
            City = "Washington",
            State = "District of Columbia",
            PostalCode = "20001-1234"
        };

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Handle_ReturnsUnauthorized_WhenHouseholdIdentifierCannotBeResolved()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        _resolver.ResolveAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
            .Returns((HouseholdIdentifier?)null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<UnauthorizedResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_ReturnsPreconditionFailed_WhenAllCasesAreCoLoaded()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(
            new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B", IsCoLoaded = true });

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        var preconditionFailed = Assert.IsType<PreconditionFailedResult<AddressValidationResult>>(result);
        Assert.Equal(PreconditionFailedReason.Conflict, preconditionFailed.Reason);
    }

    [Fact]
    public async Task Handle_AllowsUpdate_WhenMixedCoLoadedAndNonCoLoaded()
    {
        // Per reviewer feedback on PR #181: a household with any non-co-loaded case
        // should retain address-update access; only fully-co-loaded households are blocked.
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(
            new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B", IsCoLoaded = true },
            new SummerEbtCase { SummerEBTCaseID = "S2", ChildFirstName = "C", ChildLastName = "D", IsCoLoaded = false });

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Handle_EvaluatesSelfServiceRulesOnNonCoLoadedSubset()
    {
        // Rules evaluation runs on the non-co-loaded subset, not the full case list:
        // co-loaded cases are excluded from the permission surface before rules apply.
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(
            new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B", IsCoLoaded = true },
            new SummerEbtCase { SummerEBTCaseID = "S2", ChildFirstName = "C", ChildLastName = "D", IsCoLoaded = false });

        await handler.Handle(command, CancellationToken.None);

        await Task.CompletedTask; // Sync assertion — NSubstitute captures synchronous .Received() calls below.
        _selfServiceEvaluator.Received(1).EvaluateHousehold(
            Arg.Is<IReadOnlyList<SummerEbtCase>>(list =>
                list.Count == 1 && list[0].SummerEBTCaseID == "S2"));
    }

    [Fact]
    public async Task Handle_ReturnsPreconditionFailed_WhenSelfServiceRulesDenyAddressUpdate()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(
            new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B", IsCoLoaded = false });
        _selfServiceEvaluator.EvaluateHousehold(Arg.Any<IReadOnlyList<SummerEbtCase>>())
            .Returns(new AllowedActions
            {
                CanUpdateAddress = false,
                AddressUpdateDeniedMessageKey = "selfServiceUnavailable"
            });

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        var preconditionFailed = Assert.IsType<PreconditionFailedResult<AddressValidationResult>>(result);
        Assert.Equal(PreconditionFailedReason.NotAllowed, preconditionFailed.Reason);
    }

    [Fact]
    public async Task Handle_AllowsUpdate_WhenNoCasesAreCoLoaded()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(
            new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B", IsCoLoaded = false });

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Handle_PassesEveryHouseholdCaseIdToStateConnector()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(
            new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B", IsCoLoaded = true },
            new SummerEbtCase { SummerEBTCaseID = "S2", ChildFirstName = "C", ChildLastName = "D", IsCoLoaded = false });

        await handler.Handle(command, CancellationToken.None);

        await _stateAddressUpdateService.Received(1).UpdateAddressAsync(
            Arg.Is<AddressUpdateRequest>(r => r.CaseIds.SequenceEqual(new[] { "S1", "S2" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_OmitsCasesWithoutIdFromStateConnectorRequest()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(
            new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B" },
            new SummerEbtCase { SummerEBTCaseID = null, ChildFirstName = "C", ChildLastName = "D" },
            new SummerEbtCase { SummerEBTCaseID = " ", ChildFirstName = "E", ChildLastName = "F" });

        await handler.Handle(command, CancellationToken.None);

        await _stateAddressUpdateService.Received(1).UpdateAddressAsync(
            Arg.Is<AddressUpdateRequest>(r => r.CaseIds.SequenceEqual(new[] { "S1" })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_AllowsUpdate_WhenNoCasesExist()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(); // empty

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Handle_ReturnsPreconditionFailed_WhenHouseholdNotFound()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        _householdRepository.GetHouseholdByIdentifierAsync(
                Arg.Any<HouseholdIdentifier>(), Arg.Any<PiiVisibility>(),
                Arg.Any<UserIalLevel>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns((HouseholdData?)null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<PreconditionFailedResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_ReturnsForbidden_WhenUserIalBelowRequired()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithBenefitType(BenefitIssuanceType.SummerEbt);
        _idProofingService.Evaluate(
                Arg.Any<ProtectedResource>(), Arg.Any<ProtectedAction>(),
                Arg.Any<UserIalLevel>(), Arg.Any<IReadOnlyList<SummerEbtCase>>())
            .Returns(new IdProofingDecision(IsAllowed: false, RequiredLevel: UserIalLevel.IAL1plus));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<ForbiddenResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_DoesNotCallStateConnector_WhenIalInsufficient()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithBenefitType(BenefitIssuanceType.SummerEbt);
        _idProofingService.Evaluate(
                Arg.Any<ProtectedResource>(), Arg.Any<ProtectedAction>(),
                Arg.Any<UserIalLevel>(), Arg.Any<IReadOnlyList<SummerEbtCase>>())
            .Returns(new IdProofingDecision(IsAllowed: false, RequiredLevel: UserIalLevel.IAL1plus));

        await handler.Handle(command, CancellationToken.None);

        await _stateAddressUpdateService.DidNotReceive()
            .UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ReturnsNotFoundResult_WhenAddressServiceReturnsValidationFailed()
    {
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.ValidationFailed("address", "Could not verify address.")));

        var handler = CreateHandler();
        var command = CreateValidCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        // Smarty verification failures become structured "not-found" results (422)
        // so the frontend routes to Address Not Found, not a generic 400.
        Assert.True(result.IsSuccess);
        var successResult = Assert.IsType<SuccessResult<AddressValidationResult>>(result);
        Assert.False(successResult.Value.IsValid);
        Assert.Equal("not-found", successResult.Value.Reason);
        await _resolver.DidNotReceive()
            .ResolveAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ReturnsDependencyFailed_WhenAddressServiceReturnsDependencyFailed()
    {
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.DependencyFailed(
                    DependencyFailedReason.Timeout,
                    "Address verification timed out.")));

        var handler = CreateHandler();
        var command = CreateValidCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<DependencyFailedResult<AddressValidationResult>>(result);
        await _resolver.DidNotReceive()
            .ResolveAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_DoesNotCallAddressValidation_WhenInputValidationFails()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "",
            City = "",
            State = "",
            PostalCode = ""
        };

        await handler.Handle(command, CancellationToken.None);

        await _addressVerificationService.DidNotReceive()
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_DoesNotCallStateConnector_WhenPolicyCheckRejects()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(
            new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B", IsCoLoaded = true });

        await handler.Handle(command, CancellationToken.None);

        await _stateAddressUpdateService.DidNotReceive()
            .UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ReturnsSuccess_WhenStateConnectorSucceeds()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.IsType<SuccessResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_ReturnsPreconditionFailed_WhenStateConnectorReturnsPolicyRejection()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();
        _stateAddressUpdateService.UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>())
            .Returns(AddressUpdateResult.PolicyRejected("HOUSEHOLD_NOT_ELIGIBLE", "Not eligible."));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        var preconditionFailed = Assert.IsType<PreconditionFailedResult<AddressValidationResult>>(result);
        Assert.Equal(PreconditionFailedReason.Conflict, preconditionFailed.Reason);
    }

    [Fact]
    public async Task Handle_LogsErrorWithDetail_WhenStateConnectorReturnsPolicyRejection()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();
        _stateAddressUpdateService.UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>())
            .Returns(AddressUpdateResult.PolicyRejected("HOUSEHOLD_NOT_FOUND", "No enrollment rows for the household."));

        await handler.Handle(command, CancellationToken.None);

        // Policy rejections are logged at Error with both the machine code and the full detail message.
        _logger.Received().Log(
            LogLevel.Error,
            Arg.Any<EventId>(),
            Arg.Is<object>(o =>
                o.ToString()!.Contains("HOUSEHOLD_NOT_FOUND") &&
                o.ToString()!.Contains("No enrollment rows for the household.")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task Handle_ReturnsDependencyFailed_WhenStateConnectorReturnsBackendError()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();
        _stateAddressUpdateService.UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>())
            .Returns(AddressUpdateResult.BackendError("BACKEND_ERROR", "Something went wrong."));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<DependencyFailedResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_ReturnsDependencyFailed_WhenStateConnectorThrowsException()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();
        _stateAddressUpdateService.UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("Connection failed"));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.IsType<DependencyFailedResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_DoesNotCallStateConnector_WhenAddressValidationFails()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();

        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.ValidationFailed("address", "Bad address")));

        await handler.Handle(command, CancellationToken.None);

        await _stateAddressUpdateService.DidNotReceive()
            .UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_PassesCancellationTokenToResolver()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();
        var cts = new CancellationTokenSource();
        var token = cts.Token;

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        await handler.Handle(command, token);

        await _resolver.Received(1).ResolveAsync(Arg.Any<ClaimsPrincipal>(), token);
    }

    [Fact]
    public async Task Handle_PassesCancellationTokenToAddressService()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();
        var cts = new CancellationTokenSource();
        var token = cts.Token;

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        await handler.Handle(command, token);

        await _addressVerificationService.Received(1).ValidateAndNormalizeAsync(
            Arg.Any<AddressUpdateOperationRequest>(), token);
    }

    [Fact]
    public async Task Handle_PassesCancellationTokenToStateConnector()
    {
        var handler = CreateHandler();
        var command = CreateValidCommand();
        var cts = new CancellationTokenSource();
        var token = cts.Token;

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        await handler.Handle(command, token);

        await _stateAddressUpdateService.Received(1)
            .UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), token);
    }

    [Fact]
    public async Task Handle_DoesNotCallResolver_WhenInputValidationFails()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "",
            City = "",
            State = "",
            PostalCode = ""
        };

        await handler.Handle(command, CancellationToken.None);

        await _resolver.DidNotReceive()
            .ResolveAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_DoesNotCallAddressService_WhenInputValidationFails()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "",
            City = "",
            State = "",
            PostalCode = ""
        };

        await handler.Handle(command, CancellationToken.None);

        await _addressVerificationService.DidNotReceive()
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ReturnsSuccess_WhenOptionalStreetAddress2IsProvided()
    {
        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "123 Main St NW",
            StreetAddress2 = "Apt 4B",
            City = "Washington",
            State = "District of Columbia",
            PostalCode = "20001"
        };

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Handle_ReturnsSuggestion_WhenSmartyNormalizesAddressForStateConnector()
    {
        var normalizedAddress = new Address
        {
            StreetAddress1 = "123 MAIN ST NW",
            City = "WASHINGTON",
            State = "DC",
            PostalCode = "20001-0001"
        };

        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = normalizedAddress,
                        WasCorrected = true,
                        IsGeneralDelivery = false
                    })));

        var handler = CreateHandler();
        var command = CreateValidCommand();

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var success = Assert.IsType<SuccessResult<AddressValidationResult>>(result);
        Assert.False(success.Value.IsValid);
        Assert.Equal("suggested", success.Value.Reason);
        Assert.Equal("123 MAIN ST NW", success.Value.SuggestedAddress?.StreetAddress1);
        await _stateAddressUpdateService.DidNotReceive()
            .UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ReturnsSuggestion_WhenSmartyNormalizedAddressDiffersFromInput()
    {
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = new Address
                        {
                            StreetAddress1 = "2400 MLK JR Ave SE",
                            City = "Washington",
                            State = "DC",
                            PostalCode = "20020"
                        },
                        WasCorrected = true,
                        IsGeneralDelivery = false
                    })));

        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "2400 Martin Luther King Jr Ave SE",
            City = "Washington",
            State = "DC",
            PostalCode = "20020"
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var success = Assert.IsType<SuccessResult<AddressValidationResult>>(result);
        Assert.False(success.Value.IsValid);
        Assert.Equal("suggested", success.Value.Reason);
        Assert.Equal("2400 MLK JR Ave SE", success.Value.SuggestedAddress?.StreetAddress1);
        await _stateAddressUpdateService.DidNotReceive()
            .UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_PersistsEnteredAddress_WhenAcceptEnteredAddressAndSmartySuggestedCorrection()
    {
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = new Address
                        {
                            StreetAddress1 = "2400 MLK JR Ave SE",
                            City = "Washington",
                            State = "DC",
                            PostalCode = "20020"
                        },
                        WasCorrected = true,
                        IsGeneralDelivery = false
                    })));

        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "2400 Martin Luther King Jr Ave SE",
            City = "Washington",
            State = "DC",
            PostalCode = "20020",
            AcceptEnteredAddress = true
        };

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var success = Assert.IsType<SuccessResult<AddressValidationResult>>(result);
        Assert.True(success.Value.IsValid);
        Assert.Equal("2400 Martin Luther King Jr Ave SE", success.Value.NormalizedAddress?.StreetAddress1);

        await _stateAddressUpdateService.Received(1).UpdateAddressAsync(
            Arg.Is<AddressUpdateRequest>(r =>
                r.Address.StreetAddress1 == "2400 Martin Luther King Jr Ave SE"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_PersistsEnteredStreet_WithDrive_WhenAcceptEnteredAddressTrue_AndSmartyCorrectedToDr()
    {
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = new Address
                        {
                            StreetAddress1 = "2207 Orchard Creek Dr",
                            City = "Newman",
                            State = "CA",
                            PostalCode = "95360-2424"
                        },
                        WasCorrected = true,
                        IsGeneralDelivery = false
                    })));

        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "2207 Orchard Creek Drive",
            City = "Newman",
            State = "CA",
            PostalCode = "95360-2424",
            AcceptEnteredAddress = true
        };

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        await _stateAddressUpdateService.Received(1).UpdateAddressAsync(
            Arg.Is<AddressUpdateRequest>(r =>
                r.Address.StreetAddress1 == "2207 Orchard Creek Drive"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_PersistsNormalizedStreet_WithDr_WhenAcceptEnteredAddressFalse_AndSmartyWasCorrectedFalse()
    {
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = new Address
                        {
                            StreetAddress1 = "2207 Orchard Creek Dr",
                            City = "Newman",
                            State = "CA",
                            PostalCode = "95360-2424"
                        },
                        WasCorrected = false,
                        IsGeneralDelivery = false
                    })));

        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "2207 Orchard Creek Drive",
            City = "Newman",
            State = "CA",
            PostalCode = "95360-2424",
            AcceptEnteredAddress = false
        };

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        await _stateAddressUpdateService.Received(1).UpdateAddressAsync(
            Arg.Is<AddressUpdateRequest>(r =>
                r.Address.StreetAddress1 == "2207 Orchard Creek Dr"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_PersistsEnteredAddress_WhenAcceptEnteredAddressAndSmartyCanonicalFailsDcAbbreviationRule()
    {
        // USPS-normalized street exceeds DC connector width → abbreviated 422 on first submit.
        // Second submit with AcceptEnteredAddress must not re-return that suggestion; persist typed street.
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = new Address
                        {
                            StreetAddress1 = "2207 Orchard Creek Drive Suite Building North Wing A",
                            City = "Newman",
                            State = "CA",
                            PostalCode = "95360-2424"
                        },
                        WasCorrected = false,
                        IsGeneralDelivery = false
                    })));

        _addressValidationService
            .ValidateAsync(Arg.Any<Address>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var addr = call.Arg<Address>();
                if ((addr.StreetAddress1?.Length ?? 0) > 30)
                {
                    return Task.FromResult(
                        AddressValidationResult.Suggestion(
                            new Address
                            {
                                StreetAddress1 = "2207 Orchard Crk Dr STE B",
                                City = addr.City,
                                State = addr.State,
                                PostalCode = addr.PostalCode
                            },
                            "abbreviated"));
                }

                return Task.FromResult(AddressValidationResult.Valid());
            });

        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "2207 Orchard Creek Drive",
            City = "Newman",
            State = "CA",
            PostalCode = "95360-2424",
            AcceptEnteredAddress = true
        };

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var success = Assert.IsType<SuccessResult<AddressValidationResult>>(result);
        Assert.True(success.Value.IsValid);
        Assert.Equal("2207 Orchard Creek Drive", success.Value.NormalizedAddress?.StreetAddress1);

        await _stateAddressUpdateService.Received(1).UpdateAddressAsync(
            Arg.Is<AddressUpdateRequest>(r =>
                r.Address.StreetAddress1 == "2207 Orchard Creek Drive"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ReturnsInvalid_WhenAcceptEnteredAddressButEnteredFailsStateValidation()
    {
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = new Address
                        {
                            StreetAddress1 = "SHORT",
                            City = "Washington",
                            State = "DC",
                            PostalCode = "20001"
                        },
                        WasCorrected = true,
                        IsGeneralDelivery = false
                    })));

        var callCount = 0;
        _addressValidationService
            .ValidateAsync(Arg.Any<Address>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                callCount++;
                return Task.FromResult(
                    callCount == 1
                        ? AddressValidationResult.Valid()
                        : AddressValidationResult.Invalid(
                            "Enter a street address shorter than 30 characters.",
                            "too_long"));
            });

        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = new string('X', 35),
            City = "Washington",
            State = "DC",
            PostalCode = "20001",
            AcceptEnteredAddress = true
        };

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var success = Assert.IsType<SuccessResult<AddressValidationResult>>(result);
        Assert.False(success.Value.IsValid);
        Assert.Equal("too_long", success.Value.Reason);
        await _stateAddressUpdateService.DidNotReceive()
            .UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>());
    }

    // The verification stand-in expands "MLK JR" to the long name, as the real address lookup does.
    private UpdateAddressCommandHandler CreateHandlerWithStreetLengthRule()
    {
        var streetLengthRule = new AddressValidationService(
            Options.Create(new AddressValidationDataSettings
            {
                StreetAbbreviations = new Dictionary<string, string> { ["MARTIN LUTHER KING JR"] = "MLK JR" },
                MaxStreetAddressLength = 30
            }),
            new EmptyBlockedAddressDataSource());

        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var request = call.Arg<AddressUpdateOperationRequest>();
                var expandedStreet = request.StreetAddress1.Replace(
                    "MLK JR", "MARTIN LUTHER KING JR", StringComparison.OrdinalIgnoreCase);
                return Task.FromResult(
                    Result<AddressUpdateSuccess>.Success(
                        new AddressUpdateSuccess
                        {
                            NormalizedAddress = new Address
                            {
                                StreetAddress1 = expandedStreet,
                                City = request.City,
                                State = request.State,
                                PostalCode = request.PostalCode
                            },
                            WasCorrected = expandedStreet != request.StreetAddress1,
                            IsGeneralDelivery = false
                        }));
            });

        return new UpdateAddressCommandHandler(
            _validator, _addressVerificationService, streetLengthRule, _resolver, _householdRepository,
            _piiVisibilityService, _idProofingService, _selfServiceEvaluator, _stateAddressUpdateService,
            _userActionRepository, _logger);
    }

    [Fact]
    public async Task Handle_SuggestsTheShortNameAgain_WhenItIsSubmittedWithoutAcceptEnteredAddress()
    {
        var handler = CreateHandlerWithStreetLengthRule();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "1234 MLK JR AVENUE SE",
            City = "Washington",
            State = "DC",
            PostalCode = "20020"
        };

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        var success = Assert.IsType<SuccessResult<AddressValidationResult>>(result);
        Assert.False(success.Value.IsValid);
        Assert.Equal("abbreviated", success.Value.Reason);
        Assert.Equal("1234 MLK JR AVENUE SE", success.Value.SuggestedAddress?.StreetAddress1);
        Assert.Equal(30, success.Value.MaxStreetAddressLength);
        await _stateAddressUpdateService.DidNotReceive()
            .UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_PersistsTheShortName_WhenItIsSubmittedWithAcceptEnteredAddress()
    {
        var handler = CreateHandlerWithStreetLengthRule();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "1234 MLK JR AVENUE SE",
            City = "Washington",
            State = "DC",
            PostalCode = "20020",
            AcceptEnteredAddress = true
        };

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        var success = Assert.IsType<SuccessResult<AddressValidationResult>>(result);
        Assert.True(success.Value.IsValid);
        await _stateAddressUpdateService.Received(1).UpdateAddressAsync(
            Arg.Is<AddressUpdateRequest>(r => r.Address.StreetAddress1 == "1234 MLK JR AVENUE SE"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_LogsLimitAndStreetLengthWithoutTheStreet_WhenNormalizedStreetIsTooLong()
    {
        const string longStreet = "12345 Some Very Long Unknown Street Name NW";
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = new Address
                        {
                            StreetAddress1 = longStreet,
                            City = "Washington",
                            State = "DC",
                            PostalCode = "20001"
                        },
                        WasCorrected = false,
                        IsGeneralDelivery = false
                    })));
        _addressValidationService
            .ValidateAsync(Arg.Any<Address>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                AddressValidationResult.Invalid(
                    "Enter a street address shorter than 30 characters.", "too_long", maxStreetAddressLength: 30)));

        var handler = CreateHandler();
        var command = CreateValidCommand();

        await handler.Handle(command, CancellationToken.None);

        _logger.Received().Log(
            LogLevel.Information,
            Arg.Any<EventId>(),
            Arg.Is<object>(o =>
                o.ToString()!.Contains("too_long") &&
                o.ToString()!.Contains("limit 30") &&
                o.ToString()!.Contains($"street length {longStreet.Length}") &&
                !o.ToString()!.Contains(longStreet)),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task Handle_LogsLimitAndStreetLengthWithoutTheStreet_WhenAcceptedEnteredStreetIsTooLong()
    {
        var enteredStreet = new string('X', 35);
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = new Address
                        {
                            StreetAddress1 = "SHORT",
                            City = "Washington",
                            State = "DC",
                            PostalCode = "20001"
                        },
                        WasCorrected = true,
                        IsGeneralDelivery = false
                    })));
        _addressValidationService
            .ValidateAsync(Arg.Any<Address>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(
                call.Arg<Address>().StreetAddress1 == enteredStreet
                    ? AddressValidationResult.Invalid(
                        "Enter a street address shorter than 30 characters.", "too_long", maxStreetAddressLength: 30)
                    : AddressValidationResult.Valid()));

        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = enteredStreet,
            City = "Washington",
            State = "DC",
            PostalCode = "20001",
            AcceptEnteredAddress = true
        };

        await handler.Handle(command, CancellationToken.None);

        _logger.Received().Log(
            LogLevel.Information,
            Arg.Any<EventId>(),
            Arg.Is<object>(o =>
                o.ToString()!.Contains("too_long") &&
                o.ToString()!.Contains("limit 30") &&
                o.ToString()!.Contains("street length 35") &&
                !o.ToString()!.Contains(enteredStreet)),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task Handle_DoesNotReturnSuggestion_WhenDifferenceIsOnlyCase()
    {
        _addressVerificationService
            .ValidateAndNormalizeAsync(Arg.Any<AddressUpdateOperationRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(
                Result<AddressUpdateSuccess>.Success(
                    new AddressUpdateSuccess
                    {
                        NormalizedAddress = new Address
                        {
                            StreetAddress1 = "123 MAIN ST NW",
                            City = "WASHINGTON",
                            State = "dc",
                            PostalCode = "20001"
                        },
                        WasCorrected = false,
                        IsGeneralDelivery = false
                    })));

        var handler = CreateHandler();
        var command = new UpdateAddressCommand
        {
            User = CreateUser("user@example.com"),
            StreetAddress1 = "123 Main St NW",
            City = "Washington",
            State = "DC",
            PostalCode = "20001"
        };

        SetupResolverReturnsEmail();
        SetupHouseholdWithCases();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.True(result.IsSuccess);
        var success = Assert.IsType<SuccessResult<AddressValidationResult>>(result);
        Assert.True(success.Value.IsValid);
        await _stateAddressUpdateService.Received(1)
            .UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_RecordsSucceededActionForEveryCaseSentToState_WhenStateConnectorSucceeds()
    {
        var handler = CreateHandler();
        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(
            new SummerEbtCase
            {
                SummerEBTCaseID = "S1",
                ApplicationId = "APP-1",
                ApplicationStudentId = "STU-1",
                ChildFirstName = "A",
                ChildLastName = "B",
                IsCoLoaded = true
            },
            new SummerEbtCase { SummerEBTCaseID = "S2", ChildFirstName = "C", ChildLastName = "D" },
            new SummerEbtCase { SummerEBTCaseID = " ", ChildFirstName = "E", ChildLastName = "F" });

        await handler.Handle(CreateValidCommand(), CancellationToken.None);

        await _userActionRepository.Received(1).RecordAsync(
            TestUserId,
            UserActionType.UpdateAddress,
            UserActionOutcome.Succeeded,
            Arg.Is<IReadOnlyList<UserCaseIdentifiers>>(cases => cases.SequenceEqual(new[]
            {
                new UserCaseIdentifiers("S1", "APP-1", "STU-1"),
                new UserCaseIdentifiers("S2", null, null)
            })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_RecordsRejectedAction_WhenStateConnectorReturnsPolicyRejection()
    {
        var handler = CreateHandler();
        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B" });
        _stateAddressUpdateService.UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>())
            .Returns(AddressUpdateResult.PolicyRejected("HOUSEHOLD_NOT_ELIGIBLE", "Not eligible."));

        await handler.Handle(CreateValidCommand(), CancellationToken.None);

        await _userActionRepository.Received(1).RecordAsync(
            TestUserId,
            UserActionType.UpdateAddress,
            UserActionOutcome.Rejected,
            Arg.Any<IReadOnlyList<UserCaseIdentifiers>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_RecordsFailedAction_WhenStateConnectorReturnsBackendError()
    {
        var handler = CreateHandler();
        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B" });
        _stateAddressUpdateService.UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>())
            .Returns(AddressUpdateResult.BackendError("BACKEND_ERROR", "Something went wrong."));

        await handler.Handle(CreateValidCommand(), CancellationToken.None);

        await _userActionRepository.Received(1).RecordAsync(
            TestUserId,
            UserActionType.UpdateAddress,
            UserActionOutcome.Failed,
            Arg.Any<IReadOnlyList<UserCaseIdentifiers>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_RecordsFailedAction_WhenStateConnectorThrowsException()
    {
        var handler = CreateHandler();
        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B" });
        _stateAddressUpdateService.UpdateAddressAsync(Arg.Any<AddressUpdateRequest>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("Connection failed"));

        await handler.Handle(CreateValidCommand(), CancellationToken.None);

        await _userActionRepository.Received(1).RecordAsync(
            TestUserId,
            UserActionType.UpdateAddress,
            UserActionOutcome.Failed,
            Arg.Any<IReadOnlyList<UserCaseIdentifiers>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ReturnsSuccess_WhenRecordingTheActionFails()
    {
        var handler = CreateHandler();
        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B" });
        _userActionRepository.RecordAsync(
                Arg.Any<Guid>(), Arg.Any<UserActionType>(), Arg.Any<UserActionOutcome>(),
                Arg.Any<IReadOnlyList<UserCaseIdentifiers>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Database unavailable"));

        var result = await handler.Handle(CreateValidCommand(), CancellationToken.None);

        Assert.IsType<SuccessResult<AddressValidationResult>>(result);
    }

    [Fact]
    public async Task Handle_RecordsActionWithoutRequestCancellationToken()
    {
        var handler = CreateHandler();
        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B" });
        using var requestAborted = new CancellationTokenSource();

        await handler.Handle(CreateValidCommand(), requestAborted.Token);

        await _userActionRepository.Received(1).RecordAsync(
            TestUserId,
            UserActionType.UpdateAddress,
            UserActionOutcome.Succeeded,
            Arg.Any<IReadOnlyList<UserCaseIdentifiers>>(),
            CancellationToken.None);
    }

    [Fact]
    public async Task Handle_LogsWarningAndSkipsRecording_WhenUserIdMissing()
    {
        var handler = CreateHandler();
        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B" });
        var userWithoutId = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Email, "user@example.com")], "Test"));

        var result = await handler.Handle(CreateValidCommand(userWithoutId), CancellationToken.None);

        Assert.IsType<SuccessResult<AddressValidationResult>>(result);
        await _userActionRepository.DidNotReceiveWithAnyArgs().RecordAsync(
            default, default, default, default!, default);
        _logger.Received().Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("no user ID")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task Handle_DoesNotRecordAction_WhenRequestStopsBeforeStateConnector()
    {
        var handler = CreateHandler();
        SetupResolverReturnsEmail();
        SetupHouseholdWithCases(new SummerEbtCase { SummerEBTCaseID = "S1", ChildFirstName = "A", ChildLastName = "B" });
        _selfServiceEvaluator.EvaluateHousehold(Arg.Any<IReadOnlyList<SummerEbtCase>>())
            .Returns(new AllowedActions { CanUpdateAddress = false });

        await handler.Handle(CreateValidCommand(), CancellationToken.None);

        await _userActionRepository.DidNotReceiveWithAnyArgs().RecordAsync(
            default, default, default, default!, default);
    }
}
