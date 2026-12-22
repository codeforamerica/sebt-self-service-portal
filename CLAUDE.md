# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project purpose
The Summer EBT (SUN Bucks) Self-Service Portal allows parents/guardians to manage Summer EBT benefits for eligible children. The portal supports multiple states (DC, CO) via a plugin architecture. See [README.md](./README.md) for full background and setup instructions.

## Interaction norms
We're colleagues working together. Neither of us is afraid to admit we don't know something or are in over our head. When we think we're right, it's _good_ to push back, but we should cite evidence.

## Code-Authoring norms
- We prefer simple, clean, maintainable solutions over clever or complex ones, even if the latter are more concise or performant. Readability and maintainability are primary concerns.
- Doing it right is better than doing it fast. You are not in a rush. NEVER skip steps or take shortcuts.
- Stay focused. Fix only what relates to your current task. Notice something else that needs work? Document it separately rather than fixing it now.
- Write evergreen code. Describe what code does, not when it was written. (i.e. avoid "newFunction")
- All user-facing strings must go through i18next. Never hardcode display text in components — reference keys via the translation functions.
- **Locale JSON files are generated — NEVER hand-edit them.** They are produced by `packages/design-system/content/scripts/generate-locales.js` from CSV exports in `packages/design-system/content/states/`. To add or change content: update the source Google Sheet, re-export the CSV, and re-run the generator (run `pnpm copy:generate` from within `apps/portal/src/SEBT.Portal.Web/` or `apps/portal/src/SEBT.EnrollmentChecker.Web/`). This also runs automatically via the `predev` and `prebuild` hooks. If a key is missing, note it as a content gap to resolve in the spreadsheet — do not add it directly to the JSON.

### Code style
- C#: 4-space indent, Allman brace style (braces on own line), nullable reference types enabled (see `.editorconfig`). Always use braces for control-flow bodies (`if`, `else`, `for`, `foreach`, `while`) even when the body is a single line.
- Frontend: TypeScript (not JavaScript). ESLint + Prettier with organize-imports plugin
- Unix line endings (LF) enforced project-wide

### Frontend styling
- **Avoid inline `style={...}` props.** They bypass the design-token system, can't be themed per state, are hard to override, and don't compose with USWDS modifier classes.
- **Reach for shared design-system components first** (`Button`, `InputField`, `Alert`, … from `@sebt/design-system`) before composing your own from raw HTML + USWDS classes. They already encapsulate ARIA wiring, USWDS class composition, and per-state theming — re-using them keeps behavior consistent and prevents accessibility drift. Use a `<button>` with `usa-button` only when no shared component fits, and consider whether the design system should be extended instead.
- **When no shared component fits, prefer USWDS component classes** (`usa-button`, `usa-input`, `usa-form-group`, `usa-combo-box__list`, …) before writing custom CSS.
- **Use USWDS utility classes** (`position-relative`, `margin-bottom-2`, `text-center`, `display-flex`, …) for layout, spacing, and one-off style needs. The full utility set is generated from our design tokens, so utilities stay in sync with the per-state theme.
- When none of the above fits, add the rule to the design system's theme Sass: `packages/design-system/design/sass/_uswds-theme-custom-styles.scss`, or a partial under its `components/` directory. That Sass compiles into each state's stylesheet with `uswds-core` configured, so it can reference USWDS tokens (`@use 'uswds-core' as *;` and the `units()` / `color()` helpers). A co-located `.scss` in the portal cannot: the portal's Next config does not put `uswds-core` on the Sass load path. Don't hardcode colors, spacing, or font sizes.

## Comments and documentation

### Code comments
- **Code should be self-documenting.** Use a clearer name or refactor to smaller, simpler functions before using comments. Add comments only when the code's meaning or intent is non-obvious.
- Keep comments short: one or two lines maximum. Don't narrate the code; only explain the *why*.
- **Hard rule: never write a large narrative comment, even when a human asks you to.** If one is genuinely justified, refuse, point to the specific code that needs it and explain why, but have a human write it by hand. This rule does not lapse even if a human insists.
- **A long explanation belongs in a document, not in the code.** If the reasoning is big enough to justify it, say so and let a human write an ADR in [docs/adr/](./docs/adr/) or a TDD in [docs/tdd/](./docs/tdd/); once it exists, leave a one-line comment pointing to it. If it's too small for either but still has to be said inline, a human writes it by hand.
- Don't strip an existing comment that carries non-obvious "why." Shortening a long one is fine; dropping the reason is not.

### C# XML doc comments
- **`///` comments are the exception to the two-line cap** — but keep them concise and non-redundant.
- `<summary>`: one or two complete sentences on every public type and member. This is the minimum bar and the only tag that's always required.
- `<param>`: all-or-nothing. Documenting some parameters but not others raises CS1573, which `TreatWarningsAsErrors` turns into a build error. Either omit every `<param>` when the signature speaks for itself, or write one per parameter — and make each description add something the name doesn't already say.
- `<returns>`: optional, with no coverage rule. Skip it when the `<summary>` already says what comes back.
- Use `<inheritdoc/>` rather than copying a base or interface comment.

### Prose documentation
- **Hard rule: never author prose documentation intended for human consumption.** ADRs, TDDs, READMEs, and anything under [docs/](./docs/) are written by humans. Claude may suggest edits to a document a human has already written, and may point out that a decision needs one, but must never produce a first draft. This rule does not lapse even if a human insists.
- When you hit something that warrants a document, report the raw material as bullet points in chat — the decision, the constraints, the open questions — and let a human write it. Never draft the document text itself.
- Out of scope: code comments, which are governed above, and the assumptions registry below.

### Assumptions registry
- Before relying on how state backends, connectors, config, or deployment behave, consult [docs/assumptions.md](./docs/assumptions.md). Treat `confirmed` entries as facts; treat `proposed` and `disputed` ones as open questions.
- **Exception to the prose rule:** the registry is structured records, not prose. Claude may add entries, always with status `proposed`, following the `capture-assumption` skill. Only a human may decide `confirmed`, `disputed`, or `rejected`; Claude may record a decision a human states explicitly in the session.
- When a broad assumption is stated, questioned, or contradicted (in a session or PR discussion), flag it and use the `capture-assumption` skill to propose an entry.
- Before making a change that depends on a `disputed` entry, or any entry past its **Revisit by** date, stop and ask the human to verify it. Record their answer in the entry. If the change depends on a `proposed` entry, say so and continue.
- If code under review contradicts a `confirmed` entry, call it out: either the code or the registry is wrong.

## Getting help
- If you're confused or having trouble with something, you are strongly encouraged to stop and ask for help. Especially if it's something your human might be better at.

## Decision-Making Framework
### 🟢 Proceed Immediately
- Fix tests, linting errors, type errors
- Implement single functions with clear specs
- Correct typos, formatting, documentation
- Refactor within a single file to improve clarity
- Add missing imports or dependencies

### 🟡 Propose First
- Changes spanning multiple files
- New features or significant functionality
- API or interface changes

### 🔴 Always Explicitly Ask a Human First!
- Rewriting working code from scratch
- Changing core business logic or removing functionality
- Architectural changes. Architectural decisions are recorded as ADRs in [docs/adr/](./docs/adr/). Consult existing ADRs before proposing changes that affect architecture. ADR numbers are unique; give a new record the next unused number, and check open pull requests for one already claimed. Numbers were previously reused across parallel branches, and ten records were renumbered to resolve that, so a citation written before then may name a different decision than it does now. Reference ADRs by filename, not number.
- Security modifications

## Designing Solutions
### 1. Build for composition
- Each service delivers one focused capability.
- When proposing major new functionality, ask: "should this be a separate service?". Be pragmatic, but default to yes if the capability is clearly independently useful. Still, always request confirmation from a human, and if the human declines a separate service, build in a highly modular way that will allow for easy extraction of a composable service later.
### 2. API-first design
- Services expose documented REST APIs.
- This project uses Swashbuckle to auto-generate OpenAPI docs from controller attributes. When adding or changing API endpoints, ensure controller actions have appropriate route, HTTP method, and response type attributes so the generated spec stays accurate.
### 3. Design for deployment
Our government partners require containers that pass security review. Every Dockerfile and `compose.yaml` change must follow these standards:
- Multi-stage builds. The deployed API and Web images use Docker Hardened Images (`dhi.io`) for every stage, run as a non-root user, and have no shell or package manager in the runtime stage. Other images use slim base images (e.g., `node:24-alpine`) and a non-root user.
- Externalize all configuration via environment variables or feature flags. Load secrets from Docker secret files (`/run/secrets`) or environment variables — NEVER hardcode in the image.
### 4. Write for handoff
- Write code assuming the state government partner agency will maintain it without us.
- Include clear README files, architecture decision records, and inline documentation explaining the "why" behind any non-obvious choices.

## Technology Stack
- Backend
  - Language/framework: C# with .NET 10
  - Key architectural libraries: ASP.NET Core, Serilog, System.Composition (MEF), EntityFramework Core
  - Package manager: NuGet
- Frontend
  - Language/framework: NextJS with TypeScript
  - Key architectural libraries: next, react, i18next, react-i18next, tanstack/react-query, zod 
  - Package manager: pnpm
  - Design system: USWDS, with design tokens specified for each state
- Containerization: Docker with Docker Compose for local development

## Testing
We follow a test-driven development (TDD) approach: write tests first to fail, then write the implementation to make them pass.

- **Backend**: xUnit for test framework, NSubstitute for mocking, Bogus for test data generation (see [docs/adr/0007-bogus-factory-pattern-for-test-data.md](./docs/adr/0007-bogus-factory-pattern-for-test-data.md)). Integration tests use Testcontainers with real MSSQL instances.
- **Frontend**: Vitest with React Testing Library for unit tests, Playwright for E2E tests.
- **Pre-commit hook**: The backend pre-commit hook runs `dotnet build` and the unit tests (the `pnpm api:test:unit` filter); integration tests run in CI. Non-compiling code cannot be committed. For TDD red-phase work, either combine test + implementation in one commit (commit at green), or use `--no-verify` for intermediate commits with a full-hook run before pushing.
- New functionality must include tests. Prefer writing the test before the implementation.
- **Backend test namespace convention**: .NET test namespaces should mirror the implementation namespace. For example, tests for `SEBT.Portal.Infrastructure.Services.JwtTokenService` belong in `SEBT.Portal.Tests.Unit.Infrastructure.Services` (file path: `apps/portal/test/SEBT.Portal.Tests/Unit/Infrastructure/Services/`). Some older tests live in a flat `Unit/Services/` directory — don't follow that pattern. Align incrementally when writing new tests or refactoring existing ones.

## Dependency Management
- Manage all .NET dependencies with NuGet
- Manage all TypeScript/frontend dependencies with pnpm
- The .NET plugin interfaces are packaged for NuGet to a local filesystem store

## Accessibility (WCAG 2.1 AA)
- USWDS components meet baseline WCAG standards. Existing USWDS primitives should be used wherever possible. But when composing/extending:
    - Provide ARIA labels/roles for interactive elements
    - Ensure keyboard navigation and visible focus states
    - Do not hardcode colors. Leverage USWDS design tokens so that contrast-tested, brand-matching colors are used.

## Security
- NEVER commit secrets or API keys.
- NEVER commit PII — this includes email addresses, even when embedded in file paths (e.g., `/Users/name@org/...`). Use relative paths or repo names in docs, plans, and specs.
- Consider the OWASP Top Ten web application security risks
- Apply CORS and rate-limiting where applicable; return safe error messages.
- In React, avoid 'dangerouslySetInnerHtml'. If rendering HTML, sanitize it first.

### Content Security Policy (CSP)
- The portal enforces a strict CSP via `apps/portal/src/SEBT.Portal.Web/src/proxy.ts`. When adding **any browser-side call to a new external domain** (API, SDK, analytics, fonts), add the domain to the appropriate CSP directive (`connect-src`, `script-src`, `style-src`, `font-src`, etc.).
- This is easy to miss because CSP is not enforced in local dev or in tests (MSW intercepts network calls). A missing entry means the feature silently fails in production — the browser blocks the request, and error-handling code gracefully degrades as if the service is down.

### Browser-facing config

Browser config (analytics keys, Socure/Smarty keys, dev toggles) is served **at request time**, not inlined at build. The variables are deliberately **unprefixed** — `GA_ID`, `AMPLITUDE_API_KEY`, `SMARTY_EMBEDDED_KEY`, and so on — because Next inlines any `NEXT_PUBLIC_*` reference into static chunks during `pnpm build`, which pins it to the build environment. See [docs/adr/0023-runtime-client-config.md](./docs/adr/0023-runtime-client-config.md).

To add a new browser-facing value:

1. `apps/portal/src/SEBT.Portal.Web/src/env.ts` — declare it in the **`server`** schema and `runtimeEnv` (no prefix).
2. `src/lib/runtime-config.ts` — add the field to `RuntimeConfig` and read it in `getRuntimeConfig()`.
3. Read it in client components with `useRuntimeConfig()`; server components can read `getRuntimeConfig()` directly.
4. If it enables a browser call to a new external domain, add that domain to the CSP in `src/proxy.ts` — and gate it on the same unprefixed variable so the policy widens at runtime too.
5. Set the value where the process runs. **No Dockerfile `ARG` and no `--build-arg` is needed or wanted** — adding one re-freezes the value to build time.
   - Docker / ECS (dev-dc, dev-co): add a `variable` to `tofu/config/{env}/variables.tf`, map it into `state_web_environment_variables` in that config's `main.tf`, and pass `TF_VAR_<name>: ${{ vars.<NAME> }}` in `.github/workflows/plan.yaml` and the matching deploy job in `deploy-ecr.yaml`. Preview stacks clone the dev-co task definition, so they inherit it.
   - IIS (DC prod): add it to `scripts/ci/templates/web.config`'s `<environmentVariables>`; the host's copy holds the real value.

Only build-identity values stay inlined (`NEXT_PUBLIC_BUILD_SHA`, `NEXT_PUBLIC_DC_CONNECTOR_SHA`) — they describe the artifact rather than the environment.

`STATE` is runtime too, and is also unprefixed. It selects a per-state USWDS stylesheet from `public/themes/` (Sass can only configure `uswds-core` once per compilation, so each state is compiled separately); that stylesheet also carries the state's `@font-face` rules. The server stamps it onto `<html data-state>`; client code reads it back via `getState()` from `@sebt/design-system`, so **never read `process.env.STATE` directly in a client component**. Adding a state means adding it to the `STATES` list in `generate-theme-css.js`.

The enrollment checker is the exception: it deploys one static export per state to its own bucket, so it keeps `NEXT_PUBLIC_STATE` and `NEXT_PUBLIC_BASE_PATH` as build inputs. Its other browser config comes from a `config.js` in the deployed bucket, written at deploy by `scripts/ci/write-checker-config.sh` and read by `src/lib/client-config.ts`. A new checker value needs a field in `client-config.ts`, an entry in that script, and an `env:` line in both write steps of `deploy-enrollment-checker.yaml`.

### Data boundary enforcement
- Enforce access control at the data boundary (the API endpoint that returns the data), not at the UI layer. Client-side guards are UX conveniences, not security controls.
- When an authenticated user lacks sufficient authorization for a specific resource (e.g., insufficient IAL for their household's cases), return a 403 with structured ProblemDetails — not a 200 with filtered/empty data. The client needs to know *why* access was denied and *what to do about it* (e.g., `requiredIal` in the ProblemDetails extensions).
- Auth claims in JWTs can go stale (e.g., household composition changes after login). Server-side checks that re-evaluate on every request are safer than trusting a token's claims about what the user is allowed to see.

### PII at rest
- Never store PII (household identifiers, case IDs, SSNs) in cleartext in the portal database when the data is only needed for lookups (e.g., cooldown checks, deduplication). Use `IIdentifierHasher` (HMAC-SHA256 with `IdentifierHasher:SecretKey`) to produce deterministic hashes for storage and lookup.
- `IIdentifierHasher.Hash()` normalizes input via `IdentifierNormalizer` (trims whitespace, strips dashes and spaces) before hashing. This means `"SEBT-001"` and `"SEBT001"` produce the same hash. Ensure read and write paths use `Hash()` consistently.
- Hashing is one-way — if there's any uncertainty about whether original cleartext values may need to be retrieved later, stop and ask a human. Encryption or another reversible approach may be more appropriate.

### State connector data boundaries
- State connectors provide read-only household data by default. The portal should not assume connectors support write-back except for well-known write operations: mailing address updates, card replacement requests (yes/no), and contact/communications preferences.
- When the portal needs to enforce business rules (e.g., cooldown periods) based on user actions, persist that state in the portal database rather than relying on state connector round-trips.

## Common Commands
**Prefer pnpm root-level scripts** (`pnpm api:test`, `pnpm api:build`, etc.) over raw `dotnet` commands. They handle working directories correctly and are the team convention. Use raw `dotnet` commands only for targeted operations like single-test filters.

### Development
```bash
dotnet restore            # Install .NET dependencies for solution/project
pnpm install              # Install all NPM dependencies
docker compose up -d      # Start MSSQL and Mailpit
pnpm dev                  # Start API + Web concurrently
```

### Build & Test
```bash
pnpm api:build            # Backend (Debug)
pnpm api:test             # All backend tests
pnpm api:test:unit        # Backend unit tests only (excludes Testcontainers/external APIs)
dotnet test --filter "FullyQualifiedName~MyTest"  # Single backend test
cd apps/portal/src/SEBT.Portal.Web && pnpm test              # Frontend tests (Vitest)
cd apps/portal/src/SEBT.Portal.Web && pnpm test:e2e          # Playwright E2E tests
pnpm ci:build             # Full Release build
pnpm ci:test              # Full Release test suite
```

#### Sandbox builds
The Claude Code sandbox blocks MSBuild's named-pipe IPC to worker nodes, causing `pnpm api:build` and `pnpm api:test` to hang for ~5 minutes. Use these instead:
```bash
pnpm claude:api:build       # dotnet build --nodeReuse:false -maxcpucount:1
pnpm claude:api:test        # dotnet test --nodeReuse:false -maxcpucount:1
pnpm claude:api:test:unit   # same, with unit-only filter
```
If a build still hangs, run `dotnet build-server shutdown` to clear stuck worker processes before retrying.

### State-Specific Development
```bash
pnpm dev:dc               # Build DC plugin + start API & Web for DC
pnpm dev:co               # Build CO plugin + start API & Web for CO
pnpm api:build-dc         # Build DC connector plugin only
pnpm api:build-co         # Build CO connector plugin only
```

### Database Migrations (EF Core)
Migrations auto-apply on startup. For manual operations, both flags are always required:
```bash
dotnet ef migrations add MigrationName \
  --project apps/portal/src/SEBT.Portal.Infrastructure/SEBT.Portal.Infrastructure.csproj \
  --startup-project apps/portal/src/SEBT.Portal.Api/SEBT.Portal.Api.csproj
```

### Linting
```bash
cd apps/portal/src/SEBT.Portal.Web && pnpm lint   # ESLint
cd apps/portal/src/SEBT.Portal.Web && pnpm knip   # Dead code detection
```

## Architecture Overview
This is a .NET 10 + Next.js 16 application following Clean Architecture. For detailed architectural decisions, see [docs/adr/0002-adopt-clean-architecture.md](./docs/adr/0002-adopt-clean-architecture.md).

### Solution Layers
- **Api** — ASP.NET Core entry point, controllers, middleware, plugin loading
- **UseCases** — Application layer: command/query handlers for auth, households
- **Core** — Domain models, service interfaces, exceptions, settings
- **Infrastructure** — EF Core DbContext, repositories, service implementations, migrations
- **Infrastructure.Seeding** — Development-only data seeding services
- **Kernel** / **Kernel.AspNetCore** — Cross-cutting base classes and ASP.NET extensions
- **Web** — Next.js 16 frontend (React 19, USWDS 3.13, i18next)
- **EnrollmentChecker.Web** — Next.js enrollment-check standalone app (separate pnpm workspace member)
- **TestUtilities** — Shared test helpers (Bogus factories, builders)
- **Tests** — xUnit + NSubstitute + Bogus + Testcontainers (MSSQL); one portal test project covering all layers incl. UseCases handler tests (no separate UseCases.Tests project post-monorepo)

#### Workspace Packages (`packages/`)
- **design-system** — USWDS design tokens, locale generation scripts, shared content
- **analytics** — Analytics instrumentation library

### Layer boundaries
- Inner layers (Kernel, Core, UseCases) must not reference web/HTTP concepts (ProblemDetails, status codes, headers, controllers). They define abstractions; outer layers (Api, Web) decide how to serialize and transport them.

### Domain model: Cases vs Applications
- A `SummerEbtCase` represents a single child with issued benefits. Most cases are auto-issued (no application). Card/EBT data and benefit delivery belong here.
- An `Application` represents a guardian-submitted application for one or more children. Only a small fraction of children have one. A Case may link to an Application, but most won't.
- State backends represent this differently: DC distinguishes cases from applications similarly to the portal; Colorado represents everything as an "application." The state connector mapping layer disaggregates into the portal's canonical model based on state-specific attributes.
- Known tech debt: `Application` still carries card lifecycle fields (`CardStatus`, `CardRequestedAt`, etc.) that belong on `SummerEbtCase`.

### Multi-State Plugin System
State-specific behavior uses MEF (System.Composition) plugins loaded at runtime from `plugins-{state}/` directories. The plugin contract (`SEBT.Portal.StatesPlugins.Interfaces`) lives in-repo at `apps/connectors/state`, and the Colorado implementation at `apps/connectors/co`. The DC implementation remains in the external `sebt-self-service-portal-dc-connector` repo (see [apps/connectors/dc/README.md](./apps/connectors/dc/README.md)). The `STATE` env var controls which state config overlay loads. See [docs/adr/0022-multi-state-plugin-approach.md](./docs/adr/0022-multi-state-plugin-approach.md) for the design rationale and [docs/adr/0017-monorepo-consolidation.md](./docs/adr/0017-monorepo-consolidation.md) for the monorepo consolidation.

**Plugin development inner loop:** The portal and in-repo connectors reference the contract as a `ProjectReference`, so `dotnet build SEBT.slnx` (or `pnpm api:build-co`) builds everything together; the CO connector's post-build target stages its DLLs into `apps/portal/src/SEBT.Portal.Api/plugins-co/`. For DC, `pnpm api:build-dc` builds the sibling `-dc-connector` checkout against the in-repo contract and stages DLLs into `plugins-dc/`. The contract still packs to `~/nuget-store/` on build, but that package is only a fallback — used by the isolated API Docker image build and by out-of-tree DC builds; its version comes from `StateConnectorInterfacesVersion` in the root `Directory.Build.props`. After building a connector, restart the API to pick up changes.

**Mock data mode:** When the `use_mock_household_data` feature flag is on (`FeatureManagement` in `appsettings.json`, overridable per state and via AWS AppConfig), the API uses in-memory mock data from `MockHouseholdRepository` instead of calling state connector plugins. This affects both reads and writes. Mock data scenarios are defined in `MockHouseholdRepository.SeedMockData()` with test personas keyed by email/phone. Colorado mock CBMS responses are the `use_mock_cbms_responses` flag.

### Frontend
Uses Next.js App Router with route groups: `(public)/` for login flows, `(authenticated)/` for protected pages. USWDS design tokens are generated via scripts before build. i18next handles internationalization with content files in `content/`.

**React Query cache:** When a mutation should update cached data before navigating, `await queryClient.invalidateQueries()` — without `await`, the redirect races ahead and the destination page renders stale cache data.

## Branch Strategy
- `main` — production source for all states
- `feature/*` — in-progress changes (all states build in CI)

## Pull Requests
All PRs (in this repo and related repos) must follow the template in [.github/pull_request_template.md](./.github/pull_request_template.md). When creating a PR, populate every section of the template: Jira ticket link, description, related PRs, and completion checklist.

## References
- USWDS Design System: https://designsystem.digital.gov
- Docker Docs: https://docs.docker.com
- Docker Compose Docs: https://docs.docker.com/compose
- OpenAPI 3.x Spec: https://spec.openapis.org/oas/latest.html
- OWASP Top Ten web application security risks: https://owasp.org/Top10/2025/ 
