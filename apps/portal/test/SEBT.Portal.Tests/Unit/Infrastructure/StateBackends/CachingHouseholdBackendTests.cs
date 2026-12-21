using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RichardSzalay.MockHttp;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.StateBackends;
using SEBT.Portal.Core.StateBackends.Configuration;
using SEBT.Portal.Core.StateBackends.Configuration.Operations;
using SEBT.Portal.Infrastructure.Services;
using SEBT.Portal.Infrastructure.StateBackends;

namespace SEBT.Portal.Tests.Unit.Infrastructure.StateBackends;

public class CachingHouseholdBackendTests
{
    private const string LookupUrl = "http://backend.test/households/lookup";
    private const string AddressUrl = "http://backend.test/households/address";

    private const string FoundResponse =
        """
        { "resultSets": [ [ { "SummerEBTCaseID": "SEBT-001", "ChildFirstName": "Ada", "ChildLastName": "Lovelace" } ] ] }
        """;

    private const string NotFoundResponse = """{ "resultSets": [ [] ] }""";

    private readonly MockHttpMessageHandler _http = new();
    private readonly RecordingHybridCache _cache = new();
    private readonly StateBackendCacheSettings _settings = new() { Enabled = true };

    private static readonly IdentifierHasher Hasher = new(
        Options.Create(new IdentifierHasherSettings { SecretKey = "TestKeyMustBeAtLeast32CharactersLong!!" }));

    private CachingHouseholdBackend CreateBackend(StateBackendConfiguration? configuration = null)
    {
        var inner = new ConfigurableStateBackend(
            configuration ?? StateBackendTestConfig.DcLookup(), _http.ToHttpClient());
        return new CachingHouseholdBackend(
            inner, _cache, Hasher, _settings, NullLogger<CachingHouseholdBackend>.Instance);
    }

    private static HouseholdLookupRequest EmailLookup(string email, bool isProofed = true) =>
        new([new IdentitySignal("email", email)])
        {
            IsProofed = isProofed,
            HouseholdIdentifier = email,
        };

    [Fact]
    public async Task LookupHouseholdAsync_RepeatedRequest_IsServedFromCache()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        CachingHouseholdBackend backend = CreateBackend();

        HouseholdLookupResult first = await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));
        HouseholdLookupResult second = await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));

        Assert.Equal(1, _http.GetMatchCount(lookup));
        Assert.Equal(HouseholdLookupStatus.Found, first.Status);
        Assert.Equal(HouseholdLookupStatus.Found, second.Status);
        Assert.Equal("SEBT-001", second.Household!.SummerEbtCases.Single().SummerEBTCaseID);
    }

    [Fact]
    public async Task LookupHouseholdAsync_DifferentProofingStatus_UsesSeparateEntries()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        CachingHouseholdBackend backend = CreateBackend();

        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test", isProofed: true));
        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test", isProofed: false));

        Assert.Equal(2, _http.GetMatchCount(lookup));
    }

    [Fact]
    public async Task LookupHouseholdAsync_EmailsDifferingOnlyByDash_DoNotShareEntry()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        CachingHouseholdBackend backend = CreateBackend();

        await backend.LookupHouseholdAsync(EmailLookup("a-b@example.test"));
        await backend.LookupHouseholdAsync(EmailLookup("ab@example.test"));

        Assert.Equal(2, _http.GetMatchCount(lookup));
    }

    [Fact]
    public async Task LookupHouseholdAsync_DifferentPortalUuid_UsesSeparateEntries()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        CachingHouseholdBackend backend = CreateBackend();

        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test") with { PortalUuid = "user-1" });
        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test") with { PortalUuid = "user-2" });

        Assert.Equal(2, _http.GetMatchCount(lookup));
    }

    [Fact]
    public async Task LookupHouseholdAsync_SignalOrder_DoesNotChangeEntry()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        CachingHouseholdBackend backend = CreateBackend();
        var email = new IdentitySignal("email", "ada@example.test");
        var dob = new IdentitySignal("dob", "2015-01-01");

        await backend.LookupHouseholdAsync(new HouseholdLookupRequest([email, dob]) { HouseholdIdentifier = "ada@example.test" });
        await backend.LookupHouseholdAsync(new HouseholdLookupRequest([dob, email]) { HouseholdIdentifier = "ada@example.test" });

        Assert.Equal(1, _http.GetMatchCount(lookup));
    }

    [Fact]
    public async Task LookupHouseholdAsync_Found_StoresEntryWithConfiguredTtl()
    {
        _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        CachingHouseholdBackend backend = CreateBackend();

        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));

        string key = Assert.Single(_cache.Keys);
        Assert.Equal(TimeSpan.FromMinutes(_settings.TtlMinutes), _cache.OptionsFor(key)!.Expiration);
        Assert.Equal(TimeSpan.FromSeconds(_settings.LocalCacheExpirationSeconds), _cache.OptionsFor(key)!.LocalCacheExpiration);
        Assert.DoesNotContain("ada@example.test", key);
    }

    [Fact]
    public async Task LookupHouseholdAsync_NotFound_StoresEntryWithNegativeTtl()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", NotFoundResponse);
        CachingHouseholdBackend backend = CreateBackend();

        HouseholdLookupResult first = await backend.LookupHouseholdAsync(EmailLookup("nobody@example.test"));
        HouseholdLookupResult second = await backend.LookupHouseholdAsync(EmailLookup("nobody@example.test"));

        Assert.Equal(HouseholdLookupStatus.NotFound, first.Status);
        Assert.Equal(HouseholdLookupStatus.NotFound, second.Status);
        Assert.Equal(1, _http.GetMatchCount(lookup));

        string key = Assert.Single(_cache.Keys);
        TimeSpan negativeTtl = TimeSpan.FromSeconds(_settings.NegativeCacheSeconds);
        Assert.Equal(negativeTtl, _cache.OptionsFor(key)!.Expiration);
        Assert.Equal(negativeTtl, _cache.OptionsFor(key)!.LocalCacheExpiration);
        Assert.NotEmpty(_cache.TagsFor(key));
    }

    [Fact]
    public async Task LookupHouseholdAsync_NotFoundWithZeroNegativeTtl_IsNotCached()
    {
        _settings.NegativeCacheSeconds = 0;
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", NotFoundResponse);
        CachingHouseholdBackend backend = CreateBackend();

        HouseholdLookupResult first = await backend.LookupHouseholdAsync(EmailLookup("nobody@example.test"));
        await backend.LookupHouseholdAsync(EmailLookup("nobody@example.test"));

        Assert.Equal(HouseholdLookupStatus.NotFound, first.Status);
        Assert.Equal(2, _http.GetMatchCount(lookup));
        Assert.Empty(_cache.Keys);
    }

    [Fact]
    public async Task LookupHouseholdAsync_NotFoundWhenCacheWriteFails_LeavesNothingCached()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", NotFoundResponse);
        CachingHouseholdBackend backend = CreateBackend();

        _cache.FailWrites = true;
        HouseholdLookupResult first = await backend.LookupHouseholdAsync(EmailLookup("nobody@example.test"));
        _cache.FailWrites = false;
        await backend.LookupHouseholdAsync(EmailLookup("nobody@example.test"));

        Assert.Equal(HouseholdLookupStatus.NotFound, first.Status);
        Assert.Equal(2, _http.GetMatchCount(lookup));
    }

    [Fact]
    public async Task LookupHouseholdAsync_WhenCacheWriteFails_ReturnsBackendResult()
    {
        _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        CachingHouseholdBackend backend = CreateBackend();
        _cache.FailWrites = true;

        HouseholdLookupResult result = await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));

        Assert.Equal(HouseholdLookupStatus.Found, result.Status);
        Assert.Empty(_cache.Keys);
    }

    [Fact]
    public async Task LookupHouseholdAsync_WithoutHouseholdIdentifier_BypassesCache()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        CachingHouseholdBackend backend = CreateBackend();
        var request = new HouseholdLookupRequest(
            [new IdentitySignal("ic", "123456"), new IdentitySignal("dob", "1980-01-01")]);

        await backend.LookupHouseholdAsync(request);
        await backend.LookupHouseholdAsync(request);

        Assert.Equal(2, _http.GetMatchCount(lookup));
        Assert.Empty(_cache.Keys);
    }

    [Fact]
    public async Task LookupHouseholdAsync_WhenBackendFails_DoesNotCacheFailure()
    {
        CachingHouseholdBackend backend = CreateBackend();
        _http.Expect(HttpMethod.Post, LookupUrl).Respond(HttpStatusCode.InternalServerError);
        _http.Expect(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => backend.LookupHouseholdAsync(EmailLookup("ada@example.test")));
        HouseholdLookupResult result = await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));

        Assert.Equal(HouseholdLookupStatus.Found, result.Status);
        _http.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task UpdateAddressAsync_InvalidatesHouseholdEntries()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        _http.When(HttpMethod.Post, AddressUrl).Respond("application/json", """{ "resultCode": "OK" }""");
        CachingHouseholdBackend backend = CreateBackend(StateBackendTestConfig.DcLookup().WithAddressUpdate(AddressUpdate()));

        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));
        WriteResult result = await backend.UpdateAddressAsync(AddressRequest("ada@example.test"));
        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, _http.GetMatchCount(lookup));
    }

    [Fact]
    public async Task LookupHouseholdAsync_WriteDuringBackendCall_DoesNotLeaveResultCached()
    {
        var lookupSent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseLookup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int lookupCalls = 0;
        _http.When(HttpMethod.Post, LookupUrl).Respond(async () =>
        {
            if (Interlocked.Increment(ref lookupCalls) == 1)
            {
                lookupSent.SetResult();
                await releaseLookup.Task;
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(FoundResponse, System.Text.Encoding.UTF8, "application/json"),
            };
        });
        _http.When(HttpMethod.Post, AddressUrl).Respond("application/json", """{ "resultCode": "OK" }""");
        CachingHouseholdBackend backend = CreateBackend(StateBackendTestConfig.DcLookup().WithAddressUpdate(AddressUpdate()));

        Task<HouseholdLookupResult> inFlight = backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));
        await lookupSent.Task;
        await backend.UpdateAddressAsync(AddressRequest("ada@example.test"));
        releaseLookup.SetResult();
        await inFlight;
        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));

        Assert.Equal(2, lookupCalls);
    }

    [Fact]
    public async Task LookupHouseholdAsync_AfterWriteCompletes_IsCachedAgain()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        _http.When(HttpMethod.Post, AddressUrl).Respond("application/json", """{ "resultCode": "OK" }""");
        CachingHouseholdBackend backend = CreateBackend(StateBackendTestConfig.DcLookup().WithAddressUpdate(AddressUpdate()));

        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));
        await backend.UpdateAddressAsync(AddressRequest("ada@example.test"));
        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));
        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));

        Assert.Equal(2, _http.GetMatchCount(lookup));
    }

    [Fact]
    public async Task UpdateAddressAsync_IdentifierCasingDiffersFromLookup_StillInvalidates()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        _http.When(HttpMethod.Post, AddressUrl).Respond("application/json", """{ "resultCode": "OK" }""");
        CachingHouseholdBackend backend = CreateBackend(StateBackendTestConfig.DcLookup().WithAddressUpdate(AddressUpdate()));

        await backend.LookupHouseholdAsync(EmailLookup("Ada@Example.test"));
        await backend.UpdateAddressAsync(AddressRequest("ada@example.test"));
        await backend.LookupHouseholdAsync(EmailLookup("Ada@Example.test"));

        Assert.Equal(2, _http.GetMatchCount(lookup));
    }

    [Fact]
    public async Task UpdateAddressAsync_WhenBackendThrows_StillInvalidates()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        CachingHouseholdBackend backend = CreateBackend();

        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));
        await Assert.ThrowsAsync<NotSupportedException>(
            () => backend.UpdateAddressAsync(AddressRequest("ada@example.test")));
        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));

        Assert.Equal(2, _http.GetMatchCount(lookup));
    }

    [Fact]
    public async Task RequestCardReplacementAsync_InvalidatesHouseholdEntries()
    {
        MockedRequest lookup = _http.When(HttpMethod.Post, LookupUrl).Respond("application/json", FoundResponse);
        CachingHouseholdBackend backend = CreateBackend();

        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));
        await Assert.ThrowsAsync<NotSupportedException>(() => backend.RequestCardReplacementAsync(
            new CardReplacementRequest(["case-token"]) { HouseholdIdentifier = "ada@example.test" }));
        await backend.LookupHouseholdAsync(EmailLookup("ada@example.test"));

        Assert.Equal(2, _http.GetMatchCount(lookup));
    }

    [Fact]
    public async Task UpdateAddressAsync_WhenInvalidationFails_ReturnsWriteResult()
    {
        _http.When(HttpMethod.Post, AddressUrl).Respond("application/json", """{ "resultCode": "OK" }""");
        CachingHouseholdBackend backend = CreateBackend(StateBackendTestConfig.DcLookup().WithAddressUpdate(AddressUpdate()));
        _cache.FailWrites = true;

        WriteResult result = await backend.UpdateAddressAsync(AddressRequest("ada@example.test"));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task RequestCardReplacementAsync_WhenInvalidationFails_SurfacesBackendException()
    {
        CachingHouseholdBackend backend = CreateBackend();
        _cache.FailWrites = true;

        await Assert.ThrowsAsync<NotSupportedException>(() => backend.RequestCardReplacementAsync(
            new CardReplacementRequest(["case-token"]) { HouseholdIdentifier = "ada@example.test" }));
    }

    [Fact]
    public async Task RequestCardReplacementAsync_WithoutHouseholdIdentifier_DoesNotInvalidate()
    {
        CachingHouseholdBackend backend = CreateBackend();

        await Assert.ThrowsAsync<NotSupportedException>(
            () => backend.RequestCardReplacementAsync(new CardReplacementRequest(["case-token"])));

        Assert.Empty(_cache.RemovedTags);
    }

    private static AddressUpdateRequest AddressRequest(string householdIdentifier) =>
        new(
            householdIdentifier,
            [],
            new AddressUpdateAddress { Line1 = "1 Main St", City = "Denver", State = "CO", Zip = "80202" });

    private static AddressUpdateOperationConfig AddressUpdate() =>
        new()
        {
            Method = StateBackendHttpMethod.Post,
            Path = "/households/address",
            Request = new RequestBinding
            {
                Map = new Dictionary<string, string>
                {
                    ["householdIdentifier"] = "householdIdentifier",
                    ["line1"] = "address.line1",
                    ["city"] = "address.city",
                    ["state"] = "address.state",
                    ["zip"] = "address.zip",
                },
            },
            Result = new ResultClassifier
            {
                Conditions = new List<ResultCondition>
                {
                    new()
                    {
                        Outcome = WriteOutcome.Success,
                        Field = "resultCode",
                        ValueIn = new List<string> { "OK" },
                    },
                },
                Default = WriteOutcome.BackendError,
            },
        };
}
