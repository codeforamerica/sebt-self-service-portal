using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SEBT.Portal.Core.Models.Household;
using SEBT.Portal.Core.StateBackends;
using SEBT.Portal.Core.StateBackends.Configuration;
using SEBT.Portal.Core.StateBackends.Configuration.Operations;
using SEBT.Portal.Infrastructure.StateBackends.Mapping;

namespace SEBT.Portal.Infrastructure.StateBackends;

public class ConfigurableStateBackend :
    IHouseholdLookupBackend,
    ICardReplacementBackend,
    IAddressUpdateBackend,
    IEnrollmentCheckBackend,
    IStateBackendHealth
{
    private readonly StateBackendConfiguration _configuration;
    private readonly HttpClient _httpClient;
    private readonly Func<string> _idempotencyKeyFactory;

    public ConfigurableStateBackend(StateBackendConfiguration configuration, HttpClient httpClient)
        : this(configuration, httpClient, () => Guid.NewGuid().ToString())
    {
    }

    // Idempotency-key factory is injectable for deterministic tests; production yields a fresh UUID.
    public ConfigurableStateBackend(
        StateBackendConfiguration configuration, HttpClient httpClient, Func<string> idempotencyKeyFactory)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(idempotencyKeyFactory);

        _configuration = configuration;
        _httpClient = httpClient;
        _idempotencyKeyFactory = idempotencyKeyFactory;
        _httpClient.BaseAddress ??= _configuration.BaseUrl;
    }

    // Capability guards derive from the loaded configuration; capabilities are not part of the ports.
    private StateBackendCapabilities Capabilities =>
        _configuration.Capabilities;

    public async Task<EnrollmentCheckResult> CheckEnrollmentAsync(EnrollmentCheckRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!Capabilities.EnrollmentCheck)
        {
            throw new NotSupportedException("Enrollment check is not supported by the state backend.");
        }

        EnrollmentCheckOperationConfig operation = _configuration.Operations.EnrollmentCheck
            ?? throw new NotSupportedException("Enrollment check is not configured for the state backend.");

        EnrollmentRequestBinding binding = operation.Request
            ?? throw new NotSupportedException("Enrollment check has no request binding configured.");

        EnrollmentResponseMapping mapping = operation.Response
            ?? throw new NotSupportedException("Enrollment check has no response mapping configured.");

        return operation.CallMode switch
        {
            EnrollmentCallMode.Batch =>
                await CheckEnrollmentBatchAsync(operation, binding, mapping, request, cancellationToken)
                    .ConfigureAwait(false),
            EnrollmentCallMode.PerChild =>
                await CheckEnrollmentPerChildAsync(operation, binding, mapping, request, cancellationToken)
                    .ConfigureAwait(false),
            _ => throw new NotSupportedException(
                $"Unsupported enrollment callMode '{operation.CallMode}'."),
        };
    }

    // Batch fan-out: one call carries every child as a correlated row; verdicts fan in by index.
    private async Task<EnrollmentCheckResult> CheckEnrollmentBatchAsync(
        EnrollmentCheckOperationConfig operation,
        EnrollmentRequestBinding binding,
        EnrollmentResponseMapping mapping,
        EnrollmentCheckRequest request,
        CancellationToken cancellationToken)
    {
        using HttpRequestMessage httpRequest = BuildRequest(operation);

        JsonArray rows = EnrollmentRequestBuilder.BuildRows(binding, request);
        httpRequest.Content = new StringContent(
            rows.ToJsonString(), Encoding.UTF8, "application/json");

        using JsonDocument document = await SendAndParseAsync(httpRequest, cancellationToken)
            .ConfigureAwait(false);

        return EnrollmentResponseCorrelator.Correlate(mapping, document.RootElement, request);
    }

    // PerChild fan-out: one call per child reading a single result object, aggregated in request order.
    private async Task<EnrollmentCheckResult> CheckEnrollmentPerChildAsync(
        EnrollmentCheckOperationConfig operation,
        EnrollmentRequestBinding binding,
        EnrollmentResponseMapping mapping,
        EnrollmentCheckRequest request,
        CancellationToken cancellationToken)
    {
        var results = new List<EnrollmentChildResult>(request.Children.Count);
        string? message = null;

        foreach (EnrollmentChild child in request.Children)
        {
            using HttpRequestMessage httpRequest = BuildRequest(operation);

            JsonObject body = EnrollmentRequestBuilder.BuildSingleChildBody(binding, child);
            httpRequest.Content = new StringContent(
                body.ToJsonString(), Encoding.UTF8, "application/json");

            using JsonDocument document = await SendAndParseAsync(httpRequest, cancellationToken)
                .ConfigureAwait(false);

            results.Add(EnrollmentResponseCorrelator.EvaluateSingleResult(
                mapping, document.RootElement, child.CheckId));

            // The result-level message is a single carrier over N per-child calls: the first
            // non-null one wins (only batch backends configure a messageField today).
            message ??= EnrollmentResponseCorrelator.ReadResultMessage(mapping, document.RootElement);
        }

        return new EnrollmentCheckResult(results, message);
    }

    public async Task<StateBackendHealth> GetHealthAsync(CancellationToken cancellationToken = default)
    {
        HealthOperationConfig? health = _configuration.Operations.Health
            ?? throw new NotSupportedException("Health check is not configured for the state backend.");

        // Liveness probe; the shared handler chain still applies the state's auth scheme.
        using HttpRequestMessage request = BuildRequest(health);

        try
        {
            using HttpResponseMessage response = await _httpClient
                .SendAsync(request, cancellationToken)
                .ConfigureAwait(false);

            return new StateBackendHealth(response.IsSuccessStatusCode);
        }
        catch (HttpRequestException)
        {
            return new StateBackendHealth(IsHealthy: false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient.Timeout surfaces as TaskCanceledException, not HttpRequestException.
            return new StateBackendHealth(IsHealthy: false);
        }
    }

    private static HttpMethod ToHttpMethod(StateBackendHttpMethod method) =>
        method switch
        {
            StateBackendHttpMethod.Get => HttpMethod.Get,
            StateBackendHttpMethod.Patch => HttpMethod.Patch,
            StateBackendHttpMethod.Post => HttpMethod.Post,
            StateBackendHttpMethod.Put => HttpMethod.Put,
            _ => throw new NotSupportedException($"Unsupported HTTP method: {method}."),
        };

    private static HttpRequestMessage BuildRequest(StateBackendOperationConfig operation) =>
        new(ToHttpMethod(operation.Method), operation.Path);

    // Shared read-path plumbing: send, fail loud on a non-success status, parse the JSON body.
    private async Task<JsonDocument> SendAndParseAsync(
        HttpRequestMessage httpRequest, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await _httpClient
            .SendAsync(httpRequest, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using Stream stream = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);
        return await JsonDocument
            .ParseAsync(stream, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<HouseholdLookupResult> LookupHouseholdAsync(HouseholdLookupRequest request, CancellationToken cancellationToken = default)
    {
        using JsonDocument document = await FetchHouseholdDocumentAsync(request, cancellationToken)
            .ConfigureAwait(false);
        return MapHouseholdLookup(document.RootElement);
    }

    /// <summary>
    /// Fetches the raw household lookup response. <see cref="CachingHouseholdBackend"/> caches this
    /// JSON instead of the mapped household so mapping changes apply to cached entries.
    /// </summary>
    internal async Task<string> FetchHouseholdResponseJsonAsync(
        HouseholdLookupRequest request, CancellationToken cancellationToken)
    {
        using JsonDocument document = await FetchHouseholdDocumentAsync(request, cancellationToken)
            .ConfigureAwait(false);
        return document.RootElement.GetRawText();
    }

    /// <summary>Maps a raw household lookup response to the canonical lookup result.</summary>
    internal HouseholdLookupResult MapHouseholdResponseJson(string responseJson)
    {
        using JsonDocument document = JsonDocument.Parse(responseJson);
        return MapHouseholdLookup(document.RootElement);
    }

    private HouseholdLookupOperationConfig HouseholdLookupOperation =>
        _configuration.Operations.HouseholdLookup
            ?? throw new NotSupportedException("Household lookup is not configured for the state backend.");

    private StateBackendResponseMapping HouseholdLookupMapping =>
        HouseholdLookupOperation.Response
            ?? throw new NotSupportedException("Household lookup has no response mapping configured.");

    private async Task<JsonDocument> FetchHouseholdDocumentAsync(
        HouseholdLookupRequest request, CancellationToken cancellationToken)
    {
        HouseholdLookupOperationConfig lookup = HouseholdLookupOperation;
        _ = HouseholdLookupMapping; // Throws before sending if the response mapping is missing.

        // Auth (when configured) is applied by the HttpClient's handler chain, not here.
        using HttpRequestMessage httpRequest = BuildRequest(lookup);

        if (lookup.Request is { } binding)
        {
            JsonObject body = StateBackendRequestBinder.BuildBody(binding, request);
            httpRequest.Content = new StringContent(
                body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        return await SendAndParseAsync(httpRequest, cancellationToken).ConfigureAwait(false);
    }

    private HouseholdLookupResult MapHouseholdLookup(JsonElement root)
    {
        HouseholdData household = StateBackendResponseMapper.MapHousehold(
            root, _configuration, HouseholdLookupMapping);

        // A lookup mapping zero cases reads as NotFound — mirrors the plugin path's contract.
        if (household.SummerEbtCases.Count == 0)
        {
            return new HouseholdLookupResult(HouseholdLookupStatus.NotFound, Household: null);
        }

        return new HouseholdLookupResult(HouseholdLookupStatus.Found, household);
    }

    public async Task<WriteResult> RequestCardReplacementAsync(CardReplacementRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (Capabilities.CardReplacement == CardReplacementCapability.None)
        {
            throw new NotSupportedException("Card replacement is not supported by the state backend.");
        }

        CardReplacementOperationConfig operation = _configuration.Operations.CardReplacement
            ?? throw new NotSupportedException("Card replacement is not configured for the state backend.");

        ResultClassifier classifier = operation.Result
            ?? throw new NotSupportedException("Card replacement has no result classifier configured.");

        if (request.CaseIds.Count == 0)
        {
            throw new ArgumentException("CaseIds must contain at least one case token.", nameof(request));
        }

        if (operation.CallMode == CardReplacementCallMode.Batch)
        {
            // One call carrying every decoded case — mirrors CO's PATCH array.
            return await ExecuteWriteAsync(
                operation,
                operation.Request,
                classifier,
                binding =>
                {
                    IReadOnlyList<IReadOnlyDictionary<string, string>> decodedCaseIds = request.CaseIds
                        .Select(OpaqueCaseId.Decode)
                        .ToList();

                    IReadOnlyDictionary<string, string> envelope = EnvelopeInputs(request.HouseholdIdentifier);
                    return binding.EachCase
                        ? StateBackendRequestBinder.BuildEachCaseBody(binding, decodedCaseIds, envelope)
                        : StateBackendRequestBinder.BuildBatchWriteBody(binding, decodedCaseIds, envelope);
                },
                policyRejectionMessage: "The household is not eligible to request a replacement via the portal.",
                cancellationToken).ConfigureAwait(false);
        }

        // One call per decoded caseId, fail-fast on the first non-success — mirrors the DC
        // connector's per-case dispatch loop.
        foreach (string caseId in request.CaseIds)
        {
            // Decode the opaque caseId into its routing fields, then overlay the envelope
            // householdIdentifier so PII does not have to live in the token.
            Dictionary<string, string> inputs = MergeWriteInputs(
                OpaqueCaseId.Decode(caseId), request.HouseholdIdentifier);

            WriteResult result = await ExecuteWriteAsync(
                operation,
                operation.Request,
                classifier,
                binding => StateBackendRequestBinder.BuildBody(binding, inputs),
                policyRejectionMessage: "The household is not eligible to request a replacement via the portal.",
                cancellationToken).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                return result;
            }
        }

        return WriteResult.Success();
    }

    private static async Task<JsonElement?> TryParseBodyAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            await using Stream stream = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);

            if (stream.CanSeek && stream.Length == 0)
            {
                return null;
            }

            using JsonDocument document = await JsonDocument
                .ParseAsync(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            // Clone so the element survives the JsonDocument being disposed.
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            // A non-JSON body still classifies on status-only conditions / the default.
            return null;
        }
    }

    public async Task<WriteResult> UpdateAddressAsync(AddressUpdateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!Capabilities.AddressUpdate)
        {
            throw new NotSupportedException("Address update is not supported by the state backend.");
        }

        AddressUpdateOperationConfig operation = _configuration.Operations.AddressUpdate
            ?? throw new NotSupportedException("Address update is not configured for the state backend.");

        ResultClassifier classifier = operation.Result
            ?? throw new NotSupportedException("Address update has no result classifier configured.");

        return await ExecuteWriteAsync(
            operation,
            operation.Request,
            classifier,
            binding =>
            {
                // Decode the opaque caseIds into routing fields; token-carried fields stay the
                // binding source.
                IReadOnlyList<IReadOnlyDictionary<string, string>> decodedCaseIds = request.CaseIds
                    .Select(OpaqueCaseId.Decode)
                    .ToList();

                Dictionary<string, string> addressInputs = BuildAddressInputs(request.Address);
                foreach ((string key, string value) in EnvelopeInputs(request.HouseholdIdentifier))
                {
                    addressInputs[key] = value;
                }

                return binding.EachCase
                    ? StateBackendRequestBinder.BuildEachCaseBody(binding, decodedCaseIds, addressInputs)
                    : StateBackendRequestBinder.BuildBatchWriteBody(binding, decodedCaseIds, addressInputs);
            },
            policyRejectionMessage: "The household is not eligible to update their address via the portal.",
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<WriteResult> ExecuteWriteAsync(
        StateBackendOperationConfig operation,
        RequestBinding? binding,
        ResultClassifier classifier,
        Func<RequestBinding, JsonNode> buildBody,
        string policyRejectionMessage,
        CancellationToken cancellationToken)
    {
        using HttpRequestMessage httpRequest = BuildRequest(operation);

        if (binding is not null)
        {
            JsonNode body = buildBody(binding);
            httpRequest.Content = new StringContent(
                body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        httpRequest.Headers.Add("Idempotency-Key", _idempotencyKeyFactory());

        using HttpResponseMessage response = await _httpClient
            .SendAsync(httpRequest, cancellationToken)
            .ConfigureAwait(false);

        JsonElement? responseBody = await TryParseBodyAsync(response, cancellationToken).ConfigureAwait(false);

        WriteClassification classification = WriteResultClassifier.Classify(
            classifier, (int)response.StatusCode, responseBody);

        return ToWriteResult(classification, policyRejectionMessage);
    }

    private static Dictionary<string, string> BuildAddressInputs(AddressUpdateAddress address)
    {
        var inputs = new Dictionary<string, string>(StringComparer.Ordinal);

        if (address.Line1 is { } line1)
        {
            inputs["line1"] = line1;
        }

        if (address.Line2 is { } line2)
        {
            inputs["line2"] = line2;
        }

        if (address.City is { } city)
        {
            inputs["city"] = city;
        }

        if (address.State is { } state)
        {
            inputs["state"] = state;
        }

        if (address.Zip is { } zip)
        {
            (string? primary, string? zip4) = SplitPostalCode(zip);
            if (primary is not null)
            {
                inputs["zip"] = primary;
            }

            if (zip4 is not null)
            {
                inputs["zip4"] = zip4;
            }
        }

        return inputs;
    }

    private static (string? Zip, string? Zip4) SplitPostalCode(string postalCode)
    {
        string trimmed = postalCode.Trim();
        int dash = trimmed.IndexOf('-');
        if (dash < 0)
        {
            return (trimmed.Length == 0 ? null : trimmed, null);
        }

        string zip = trimmed[..dash].Trim();
        string zip4 = trimmed[(dash + 1)..].Trim();
        return (
            zip.Length == 0 ? null : zip,
            zip4.Length == 0 ? null : zip4);
    }

    private static Dictionary<string, string> EnvelopeInputs(string? householdIdentifier)
    {
        var inputs = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(householdIdentifier))
        {
            inputs["householdIdentifier"] = householdIdentifier;
        }

        return inputs;
    }

    private static Dictionary<string, string> MergeWriteInputs(
        IReadOnlyDictionary<string, string> decodedCaseId,
        string? householdIdentifier)
    {
        var inputs = new Dictionary<string, string>(decodedCaseId, StringComparer.Ordinal);
        foreach ((string key, string value) in EnvelopeInputs(householdIdentifier))
        {
            inputs[key] = value;
        }

        return inputs;
    }

    private static WriteResult ToWriteResult(WriteClassification classification, string policyRejectionMessage) =>
        classification.Outcome switch
        {
            WriteOutcome.Success => WriteResult.Success(),
            WriteOutcome.PolicyRejection => WriteResult.PolicyRejected(
                "POLICY_REJECTION", classification.Message ?? policyRejectionMessage),
            WriteOutcome.BackendError => WriteResult.BackendError(
                "BACKEND_ERROR", classification.Message ?? "The state backend returned an error."),
            _ => throw new NotSupportedException(
                $"Write outcome '{classification.Outcome}' is not supported."),
        };
}
