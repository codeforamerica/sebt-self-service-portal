---
description: "Mailing address update: autocomplete and validation"
keywords: usps mailing address update validation verification Smarty autocomplete general delivery
---

# Mailing address validation

This guide explains how Smarty is used for address validation and autocomplete in the SEBT portal’s mailing-address update flow.

## At a glance

The portal has two separate Smarty integrations:

- **Frontend autocomplete** calls [Smarty US Autocomplete Pro](https://www.smarty.com/docs/apis/us-autocomplete-pro-api/reference) directly from the browser using an embedded key. It helps someone choose a well-formed address and can fill the street, unit, city, state, and ZIP fields. It is optional and is not the final validation gate.
- **Backend verification** calls [Smarty US Street](https://www.smarty.com/docs/apis/us-street-api/reference) with a server-side secret key when the user submits an address update. The API validates deliverability and normalizes the address before proceeding to state-specific checks and the state connector. This runs whether or not the user used autocomplete.

These are separate credentials, and enabling one does not enable the other. Each part of the flow has its own switch:

| Concern | Switch | Set on |
| --- | --- | --- |
| Backend verification | `Smarty:Enabled` | API |
| Browser autocomplete | `SMARTY_EMBEDDED_KEY` (present and non-empty) | Web server process |
| Who may update an address | `SelfServiceRules:AddressUpdate` | API |
| State-specific address rules | `AddressValidationPolicy`, `AddressValidationData` | API |

No feature-management flag substitutes for any of these. Turning Smarty off does not turn off the state-specific rules, and the self-service rules do not turn Smarty on or off.

## How an address update works

1. An authenticated household member opens the mailing-address update flow. Whether a household may use it is decided by the state's self-service rules (see step 6).
2. In the street-address field, the browser may request Smarty autocomplete suggestions as the user types. If enabled, requests wait until the user pauses typing for 300 ms and has entered at least 3 characters. Results favor the state's own addresses (DC, VA, and MD for DC; CO for CO) but don't exclude other states. A multi-unit result can trigger a second lookup to show unit choices. Selecting a result fills the form fields, but the form remains editable.
3. If autocomplete is not configured, or the suggestion request fails, the user can still enter the address manually. Autocomplete is an input aid, not proof that the submitted address is valid.
4. On submit, the API trims the entered address and sends it to Smarty US Street. A deliverable result is mapped to the portal's address fields, including unit information and ZIP+4 when present.
5. The backend then applies state-configured address rules to the normalized address: blocked-address checks and, where configured, street-line length/abbreviation rules. If a check fails, the API returns that result and stops. If Smarty corrected the address, the API returns the corrected version as a suggestion, and nothing is saved yet. The user can accept the suggestion or keep their original entry. Their choice is sent back to the API as a new request, so verification and the state rules run again. If they keep their original entry, the state rules are checked against what they typed, and that typed address is what gets saved.
6. Once the address is accepted, the backend checks whether this household may update its address: identity verification level, co-loaded cases, and the state's [self-service rules](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/tdd/self-service-rules.md). Only then does it call the state address-update connector ([`UpdateAddressCommandHandler`](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.UseCases/Household/UpdateAddress/UpdateAddressCommandHandler.cs) runs these steps in order). Because these checks come after verification, a user who is denied here has already used a Smarty lookup.

### Backend outcomes are not interchangeable

- A valid, deliverable Smarty match that passes the state rules produces a normalized address, and the update continues.
- Some results are suggestions. The API returns HTTP 422 with status suggestion, and the user chooses before anything is saved:
  - `suggested`: Smarty corrected the address.
  - `abbreviated`: a state length rule shortened the street name.
- Some results are validation failures. The API returns HTTP 422 with status invalid, and the user must change the address:
  - `not-found`: covers every Smarty-side failure. That means no match, not deliverable, or a General Delivery address the state doesn't accept.
  - `blocked`: the address is on the state's blocked list.
  - `too_long`: the street line is over the state's length limit and can't be abbreviated to fit.
- Some results are dependency failures: a timeout, a network or HTTP error, or an empty or malformed Smarty response. The API returns HTTP 502. This is not a judgment that the address is invalid. The API does not treat an unavailable Smarty as a pass, and it does not save the address anyway.

Smarty lookups emit [structured outcome logging](https://github.com/codeforamerica/sebt-self-service-portal/blob/0cc97665dda3e10eb4e6c9935b289532f1ce8ff7/apps/portal/src/SEBT.Portal.Infrastructure/Services/SmartyAddressVerificationService.cs#L245) for operations, including status, candidate count, DPV match code, outcome, and duration. Lookups that end in a dependency failure log at Error level, and everything else logs at Information, so alerts can key on the level. The API sends Smarty credentials in the request URL, so don't enable logging that records full outbound request URLs. Address fields must not be logged.

## Frontend autocomplete

The [autocomplete component](https://github.com/codeforamerica/sebt-self-service-portal/tree/main/apps/portal/src/SEBT.Portal.Web/src/features/address/components/AddressAutocomplete) is an accessible async combobox in the address form. It cancels stale requests as the user keeps typing. On any request failure it shows no suggestions and leaves manual entry working, so the field degrades to plain text entry.

## Backend verification and state-specific rules

The [backend verifier](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Infrastructure/Services/SmartyAddressVerificationService.cs) calls Smarty US Street with the configured secret key (`AuthId` and `AuthToken`). It uses the configured base URL and timeout, selects the best match, and maps Smarty's structured response into the portal address model.

An address counts as deliverable when Smarty's [DPV match code](https://www.smarty.com/docs/apis/us-street-api/reference) is `Y` (confirmed), `S` (confirmed by ignoring the unit), or `D` (building confirmed, unit missing). Accepting `D` means **an address missing its apartment or unit number still passes**.

General Delivery addresses skip the DPV check and are governed by `AddressValidationPolicy:AllowGeneralDelivery`. If the state disallows General Delivery and the typed address already says so, the API rejects it without calling Smarty. That check also runs when `Smarty:Enabled` is false.

After Smarty normalization, a separate [state-rule service](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Infrastructure/Services/AddressValidationService.cs) checks the address against configured reference data. These checks don't call Smarty. Depending on the state configuration, the reference data can include:

- **Inline blocked addresses** (`BlockedAddresses`): matched on street line 1 alone, without ZIP. Common street types are expanded before comparing ("St" matches "Street"). Directions such as NW are kept.
- **Blocked-address CSV** (`BlockedAddressFilePath` or `BlockedAddressFile`) matches on street and five-digit ZIP. Directions and unit numbers are ignored when comparing, so a CSV row still matches when Smarty adds "N" or leaves "Ste 200" on the street line. Choose one source for the CSV.
  - **File on disk** (`BlockedAddressFilePath`). A state can keep its list in its own repository. Specify an absolute path or one relative to the API's content root, such as `state-assets/co/blocked-addresses.csv`.
  - **Embedded file** (`BlockedAddressFile`). The build compiles the CSV from [`SEBT.Portal.Infrastructure/BlockedAddresses/`](https://github.com/codeforamerica/sebt-self-service-portal/tree/main/apps/portal/src/SEBT.Portal.Infrastructure/BlockedAddresses). Changing it requires a rebuild and redeploy.
- **Street-length limit** (`MaxStreetAddressLength`, `StreetAbbreviations`): when street line 1 is too long, the API tries the state's abbreviations and offers the shortened version as a suggestion. If no abbreviation makes it fit, the address is rejected.

A state can use the inline list and one CSV at the same time. If you configure both CSV sources, the API uses `BlockedAddressFilePath` and logs a warning. The warning reports whether the embedded file exists, but the API ignores it either way.

These rules address state or downstream delivery constraints. Smarty's USPS validation does not replace them. Conversely, these local rules do not establish that an address is USPS-deliverable.

## Configuration and enabling the feature

Configuration is per state and environment. The table shows each key and its default from the shared [`appsettings.json`](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Api/appsettings.json). Override values in the state's own configuration source rather than changing a shared default. The [DC](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Api/appsettings.dc.example.json) and [CO](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Api/appsettings.co.example.json) example files show each state's values.

| Setting | Default | Purpose |
| --- | --- | --- |
| `Smarty:Enabled` | `false` | Selects the real backend Smarty verifier. When false, the API uses a pass-through verifier that makes no Smarty request; General Delivery policy and the state rules still apply. |
| `Smarty:AuthId` | empty | The ID half of the Smarty secret key. Required when `Smarty:Enabled` is true, or the API fails at startup. |
| `Smarty:AuthToken` | empty | The token half of the Smarty secret key. Required when `Smarty:Enabled` is true, or the API fails at startup. |
| `Smarty:BaseUrl` | `https://us-street.api.smarty.com` | US Street API host. |
| `Smarty:TimeoutSeconds` | `20` | HTTP timeout; validated to be between 1 and 120 seconds. Keep it well under 30: the web tier gives up on any request after 30 seconds, while the API may still be working. |
| `AddressValidationPolicy:AllowGeneralDelivery` | `true` | Whether General Delivery addresses are accepted. Turning it off can exclude people without a fixed address; make this a state/program policy decision. |
| `AddressValidationData:BlockedAddresses` | empty | Inline blocked streets for the state. |
| `AddressValidationData:BlockedAddressFilePath` | empty | Absolute path to a blocked-address CSV or a path relative to the API's content root. When this path is set at startup, the API fails to start if it cannot find or read the file or if the header is wrong. |
| `AddressValidationData:BlockedAddressFile` | empty | Name of a CSV embedded in the infrastructure assembly. An unknown name fails startup validation only when `BlockedAddressFilePath` is empty. |
| `AddressValidationData:StreetAbbreviations` | empty map | Full-to-short street-name substitutions used when a line-length limit applies. |
| `AddressValidationData:MaxStreetAddressLength` | `0` | Maximum line-1 length; zero disables this constraint. |
| `SMARTY_EMBEDDED_KEY` (web process) | unset | Enables browser autocomplete when non-empty. Omit/empty disables suggestions but keeps manual address entry available. |
| `SelfServiceRules:AddressUpdate` | state-defined | Controls whether address update is offered and permitted, per issuance type and card status. |

`Smarty:Enabled` and `AddressValidationPolicy` are read on each request, so they take effect when `AppConfig` reloads.

Restart the API after changing `AddressValidationData`. If `BlockedAddressFilePath` is set at startup, the API loads the CSV immediately. Otherwise, it selects the CSV source on the first address update, using any path AppConfig has supplied by then. The first update also reads the inline list and street-length rules. Once loaded, these values stay in use until the API restarts.

### Turning on backend verification

1. Obtain a Smarty secret key. The non-production AWS environments for all states share one Smarty account owned by Code for America. Provision the key for the target environment:
   - **AWS (ECS)**: set `SMARTY_AUTH_ID` and `SMARTY_AUTH_TOKEN` in Doppler, which syncs them to Secrets Manager. The API reads them from there as `Smarty__AuthId` and `Smarty__AuthToken` ([`sebt_application/main.tf`](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/tofu/modules/sebt_application/main.tf)). Doppler is the source of truth, so change the values there rather than in the AWS console.
   - **IIS (DC production)**: set `Smarty:AuthId` and `Smarty:AuthToken` in `appsettings.Production.json`, replacing the release package's `YOUR_SMARTY_*` placeholders ([`publish-api.sh`](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/scripts/ci/publish-api.sh) generates that template).
   - **Local development**: Aspire loads them from Doppler.
2. Set `Smarty:Enabled` to `true`. On IIS this goes in `appsettings.Production.json`, where the release template already sets it. On AWS it goes in the `AppConfig` settings profile. Never put credentials in `AppConfig`.
3. Review the state’s `AddressValidationPolicy` and `AddressValidationData` values, including General Delivery, blocked-address data, and any downstream street-length requirements.
4. Confirm the state's address-update connector is configured and the self-service rules allow the households that should use it.
5. Deploy/apply the configuration and verify a successful lookup and representative negative cases in a non-production environment. Check the structured Smarty outcome logs for lookup health; do not use real household PII as a test fixture.

### Turning on frontend autocomplete

1. Provision a Smarty embedded key for the environment and restrict it to the portal's hostnames in Smarty. If the deployed hostname isn't on that list, Smarty rejects every request and the form silently shows no suggestions. Smarty treats `example.gov` and `www.example.gov` as different hostnames, so list every hostname the portal answers on.
2. Set **`SMARTY_EMBEDDED_KEY` on the web/Next.js server process** for the target environment. The server reads it on each request and passes it to the browser, so no rebuild is needed. Don't use the old `NEXT_PUBLIC_SMARTY_EMBEDDED_KEY` name or a build argument, which would fix the value at build time. The [runtime client config ADR](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/adr/0023-runtime-client-config.md) explains why.
   - **AWS (ECS)**: set the `SMARTY_EMBEDDED_KEY` GitHub environment variable; the deploy workflow passes it to the web task.
   - **IIS (DC production)**: fill in the `SMARTY_EMBEDDED_KEY` entry in the web tier's [`web.config`](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/scripts/ci/templates/web.config), which ships empty.
3. Ensure the browser can connect to `https://us-autocomplete-pro.api.smarty.com`. The [Content Security Policy](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/proxy.ts) already allows this endpoint in `connect-src`.
4. Verify the form shows suggestions with the key present and still accepts manual input with the key absent. A changed value takes effect when the web process restarts: a new deployment on ECS, or an app pool recycle on IIS, which saving `web.config` typically triggers.

## Troubleshooting

Start with where the failure occurs: API startup, autocomplete while typing, or verification after clicking Continue. For submit-time issues, search the API logs for `Smarty US Street lookup` in the [Smarty verifier](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Infrastructure/Services/SmartyAddressVerificationService.cs). Use the structured fields; don’t log address fields, credentials, full request URLs, or raw vendor responses.

### The API won't start

- With `Smarty:Enabled` set to `true`, check that the API receives both `Smarty:AuthId` and `Smarty:AuthToken` from its configuration (Secrets Manager on AWS, `appsettings.Production.json` on IIS) and that `Smarty:TimeoutSeconds` is within 1–120. The [Smarty settings validator](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Infrastructure/Configuration/Validators/SmartySettingsValidator.cs) names the missing or invalid setting in the startup error.
- If `AddressValidationData:BlockedAddressFilePath` is set, check the full path in the startup error. Relative paths start at the API's content root (`/app` in the container or the API project folder with `dotnet run`). Confirm the file exists there and the account running the API can read it. If line 1 is wrong, compare it with the exact header in the error message.
- If `AddressValidationData:BlockedAddressFile` is set and `BlockedAddressFilePath` is empty, confirm the name matches a CSV embedded in the deployed API build. The [address data validator](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Infrastructure/Configuration/Validators/AddressValidationDataSettingsValidator.cs) fails startup if the file is missing.

### Continue shows a generic error instead of saving

For a Smarty dependency failure, the [address form](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/features/address/components/AddressForm/AddressForm.tsx) keeps the entered address and shows the localized equivalent of “An error occurred on our end. Please try again.” It does not show the provider’s timeout text, go to Address Not Found, or save the address. The [API endpoint](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Api/Controllers/Household/HouseholdController.cs) returns `502 Bad Gateway` for verification provider errors, and the [frontend retries](https://github.com/codeforamerica/sebt-self-service-portal/blob/0cc97665dda3e10eb4e6c9935b289532f1ce8ff7/apps/portal/src/SEBT.Portal.Web/src/features/address/api/client.ts#L88-L94) a 5xx response up to two more times, 1 and 2 seconds apart. One click can therefore produce up to three lookup events, and when Smarty is timing out the user may wait roughly three times `Smarty:TimeoutSeconds` before the error appears, capped at 30 seconds per attempt (about a minute at the default of 20). Check the lookup events before attributing a generic alert to Smarty.

| Lookup outcome             | What to check                                                                                                                                                                                                                                                                                |
| -------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `HttpError`                | Read `StatusCode` for the upstream Smarty response, not the portal API status. In the [US Street API reference](https://www.smarty.com/docs/apis/us-street-api/reference), `401` means credentials are incorrect or inactive; `402` means the associated account has no active subscription; `429` means the account's rate limit was exceeded. |
| `Timeout`                  | Compare `DurationMs` with `Smarty:TimeoutSeconds` and check for upstream latency.                                                                                                                                                                                                            |
| `TransportFailure`         | Use `HttpRequestError` to narrow down DNS, connectivity, or ECS outbound access.                                                                                                                                                                                                             |
| `EmptyBody` / `ParseError` | Smarty sent a blank or unreadable response. `ParseError` records `JsonPath` when available, not the raw response body. An empty JSON array (`[]`) is instead a successful response with no candidates.                                                                                       |

These dependency outcomes are logged at Error level. Use their rate to investigate or configure alerts; Error logging itself does not mean an alert is configured.

### A known address shows Address Not Found

- `NoCandidates`: Smarty found no match. Check the street, unit, city, state, and ZIP.
- `NotDeliverable`: Smarty returned a candidate, but its logged Delivery Point Validation (DPV) code was missing or wasn’t one of the portal’s accepted codes (`Y`, `S`, `D`).
- `GeneralDeliveryRejected`: The state disallows General Delivery and Smarty identified the candidate as such. If the entered street lines already identify it as General Delivery, the [verifier rejects it before calling Smarty](https://github.com/codeforamerica/sebt-self-service-portal/blob/0cc97665dda3e10eb4e6c9935b289532f1ce8ff7/apps/portal/src/SEBT.Portal.Infrastructure/Services/SmartyAddressVerificationService.cs#L67-L75), so there’s no lookup event. The same check runs when `Smarty:Enabled` is false.
- `Verified`: Smarty accepted the address, but the state's blocked list rejected it. A `blocked` result also shows Address Not Found ([address form](https://github.com/codeforamerica/sebt-self-service-portal/blob/0cc97665dda3e10eb4e6c9935b289532f1ce8ff7/apps/portal/src/SEBT.Portal.Web/src/features/address/components/AddressForm/AddressForm.tsx#L257-L262)). Check the state's `BlockedAddresses` list and its CSV. Search the API logs for `Blocked-address CSV loaded` to identify the file in use.

### No suggestions appear, or an entered typo is saved

- While typing: Confirm `SMARTY_EMBEDDED_KEY` is nonblank on the web process. If there are browser requests but no suggestions, check the Network and Console tabs. A warning such as `[AddressAutocomplete] Smarty API returned 401` points to the key or its [allowed hostnames](https://www.smarty.com/docs/account/authentication). A CSP violation points to `connect-src` in [`proxy.ts`](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/proxy.ts), which must allow `us-autocomplete-pro.api.smarty.com`. Manual entry remains available.
- After clicking Continue: Check the effective API setting `Smarty:Enabled`. When it’s `false`, the pass-through verifier doesn’t correct addresses or suggest a normalized alternative. State-specific rules still run. The [Colorado preview deploy script](https://github.com/codeforamerica/sebt-self-service-portal/blob/0cc97665dda3e10eb4e6c9935b289532f1ce8ff7/scripts/preview/deploy-co.sh#L171) sets backend Smarty to `false`.
- On the suggestion page: if the user chose the address they entered, the typed version is saved even though Smarty corrected it. That is expected behavior, not a failure.

### A blocked address gets through, or an abbreviation keeps appearing

- For a missed block, search the API logs for `Blocked-address CSV loaded`. It lists the source (`path` or `embedded`), file, entry count, and number of rows dropped. The API logs this when it selects the CSV source, either at startup for a configured path or on the first address update otherwise. If you see `No blocked-address CSV is configured`, only the inline list applies.
- If the API dropped rows, check that each row has at least six columns, a street or PO box, and at least five digits in the ZIP field. The API uses the first five digits of a ZIP+4. Dropped rows do not count toward the blocked list.
- If the address is on the list and still gets through, compare it with the street line the API checks after normalization. The inline list matches normalized street line 1 alone: `St` and `Street` are equivalent, but directions like `NW` are retained. The CSV matches on a looser street comparison plus the five-digit ZIP; it ignores standalone directions and trailing unit information. See the [state address validation service](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Infrastructure/Services/AddressValidationService.cs).
- For an abbreviated suggestion, check `AddressValidationData:MaxStreetAddressLength` and `StreetAbbreviations`. A normalized line over the limit can trigger a shorter suggestion. Choosing the entered address does not bypass state validation: the [update handler](https://github.com/codeforamerica/sebt-self-service-portal/blob/0cc97665dda3e10eb4e6c9935b289532f1ce8ff7/apps/portal/src/SEBT.Portal.UseCases/Household/UpdateAddress/UpdateAddressCommandHandler.cs#L89-L112) checks it separately. If no configured abbreviation fits, the state validator returns `too_long`.

### Smarty verifies the address, but the update is refused

A successful lookup does not mean the address was saved. The [update handler](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.UseCases/Household/UpdateAddress/UpdateAddressCommandHandler.cs) can still refuse the update because identity verification is required, the household has only co-loaded benefits, or the state’s self-service rules deny the action. Check the API response and address-update logs rather than the Smarty lookup alone.

### A configuration change doesn't take effect

| What changed                                                                     | When it takes effect                                                                                                                  |
| -------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| `Smarty:Enabled` or `AddressValidationPolicy:AllowGeneralDelivery` via AppConfig | On a new API request after the updated configuration reloads.                                                                         |
| `AddressValidationData` settings                                                 | After the API restarts with the updated configuration.                                                                                |
| Contents of an embedded blocked-address CSV                                      | After an API rebuild and redeploy. Restarting the old build is not enough.                                                            |
| Contents of a blocked-address CSV at `BlockedAddressFilePath`                    | Replace the file and restart the API. If the file is part of the container image, build and deploy a new image.                      |
| `SMARTY_EMBEDDED_KEY`                                                            | After the web process restarts or is redeployed with the new environment value. No frontend rebuild is needed just to change the key. |

## Where to go for generated API details

This guide intentionally avoids duplicating the DocFx-generated class documentation. Use those API pages for class properties and method-level reference:

- [UpdateAddressCommandHandler](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.UseCases.Household.UpdateAddressCommandHandler.html)
- [SmartyAddressVerificationService](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Infrastructure.Services.SmartyAddressVerificationService.html)
- [AddressValidationService](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Infrastructure.Services.AddressValidationService.html)
- [SmartySettings](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Core.AppSettings.SmartySettings.html), [AddressValidationPolicySettings](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Core.AppSettings.AddressValidationPolicySettings.html), and [AddressValidationDataSettings](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Core.AppSettings.AddressValidationDataSettings.html)
- [SmartySettingsValidator](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Infrastructure.Configuration.Validators.SmartySettingsValidator.html)
- [AddressUpdateRequest](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Core.StateConnector.AddressUpdateRequest.html)

## Related documentation

- [Load state-owned files alongside the API](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/adr/0039-load-state-owned-files-with-the-api.md) (ADR), for why the API loads each state's files from its own directory.
- [Serve browser-facing config at request time](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/adr/0023-runtime-client-config.md) (ADR), for why browser keys are read at request time.
- [Self-service rules TDD](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/tdd/self-service-rules.md), for who may update an address.
- [Smarty address autocomplete TDD](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/tdd/smarty-address-autocomplete.md), the original autocomplete design. It predates the runtime config change and still names `NEXT_PUBLIC_SMARTY_EMBEDDED_KEY`.
- [Smarty authentication](https://www.smarty.com/docs/account/authentication), for embedded and secret keys.
