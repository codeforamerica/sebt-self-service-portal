# 39. Load state-owned files alongside the API

Date: 2026-12-22

## Status

Proposed.

## Context

Colorado's blocked-address list is compiled into the API. Even a one-row correction requires a portal pull request, a rebuild and a deploy. The state should be able to review and maintain that list in its own repository.

Colorado needs to distinguish the same street address in two cities. The CSV matches on street and ZIP code. The inline list in DC's example settings matches on street alone.

[Let a state own its design tokens](0036-state-owned-design-tokens.md) proposes one asset repository per handed-off state. The web build reads the tokens. The running API needs access to the blocked-address list, and one API image serves several states.

## Decision

**Ship each state's data files in `state-assets/{state}/` under the API's content root. Let the state's settings name the files the API should load.** A directory per state lets two states supply a file with the same name in one image. The API can use the same paths whether the portal or the state runs the build.

The API already reads `appsettings.{state}.json` for the state selected by `STATE`. Use that file to point to the data. Load and validate configured files at startup so a broken file surfaces before a household needs it. As with [the configurable state backend](0020-config-driven-state-backend-adapter.md), the API resolves relative paths from its content root and accepts absolute paths. Each new kind of file needs a setting, validation rules and a publish rule. The API project's publish rule for `state-assets/` covers only CSVs.

### The first file is the blocked-address CSV

For Colorado, the proposed `appsettings.co.json` contains just this setting.

```json
{
  "AddressValidationData": {
    "BlockedAddressFilePath": "state-assets/co/blocked-addresses.csv"
  }
}
```

The API reads only the configured CSV. If the path is set at startup, the API loads the CSV before serving requests. The API refuses to start if it can't find or read the file or if the first line doesn't match the expected header exactly. The parser reads columns by position, so a reordered export could otherwise appear to load successfully while failing to block the addresses on it.

A configured path takes precedence over `BlockedAddressFile`. If both are set, the API warns and ignores the embedded copy, which may be stale. The API never falls back to the embedded copy if the file on disk fails to load. With an empty path, the API uses the named embedded CSV, if any. The inline `BlockedAddresses` list always applies.

The API logs the source, file, entry count and number of dropped rows. It skips malformed rows and warns if it dropped any rows or the CSV has no usable entries. Neither warning prevents startup. Logs and errors must never include address data.

### Which settings take effect

In increasing order of precedence, the API reads the shared and environment-specific settings, development user secrets, the state's settings, environment variables, command-line arguments and AWS AppConfig. For example, an empty path in AppConfig at startup can override a path in the image and leave the embedded CSV in use.

If no path is set at startup, the API validates any embedded file name immediately and selects the CSV source on the first address update. This lets it use a path that AppConfig supplies before that request. Once selected, the source stays in use until the API restarts.

### What the deployment must check

The state repositories and the portal deployment still need changes to supply these files. The state will commit the CSV and a non-secret `config/appsettings.json` together so reviewers can check the data and its path in one change.

The API accepts arbitrary settings in its state configuration and runs with access to credentials. Checking for secret names alone would still let a state change unrelated API behavior or point to another state's file. Both the state repository and the portal deployment must check that the file contains one JSON document with exactly the agreed setting and path for that state.

The deployment will generate `appsettings.{state}.json` from the validated value and copy only the agreed CSV into the state's directory. Generating the settings file prevents duplicate JSON keys from changing what the API reads after validation.

The current dev deployment applies the infrastructure changes without waiting for the new API to start. The workflow can report success even if the API fails to start.

## Consequences

- A state reviews changes to its own list. A valid row can still block the wrong household, so format checks alone are insufficient.
- Shipping files with the API avoids a runtime dependency on a repository or storage service. Replacing a file requires an API restart. For files in the image, a change requires a new image and a deploy.
- Every site receives every file in the shared image. Only data suitable for distribution with that image can go in it. Each state must confirm that its list can be shared this way.
- Existing configurations keep working. Colorado's example settings and tests still use the embedded CSV. Once Colorado maintains its own copy, the two can diverge.
- Adding a setting to the state's file requires updating the checks in both repositories.

## Open questions

- Who approves changes to the settings a state can supply?
- How should a change in a state's repository trigger a new build and deploy?
- How will the [shared image build proposed in ADR 0038](0038-hardened-container-images.md#not-in-this-change) get the state's files? Its checkout won't include files staged by the portal workflow before the build.
- When can we retire Colorado's embedded CSV?
