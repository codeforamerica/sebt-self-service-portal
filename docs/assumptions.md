# Assumptions

Facts about the world this code relies on that the code itself can't prove. Claude adds entries as `proposed`; a human sets `confirmed`, `disputed`, or `rejected`, or corrects the text. See `.claude/skills/capture-assumption/SKILL.md` for the format.

A monthly workflow (`.github/workflows/assumptions-review.yaml`) opens an issue listing entries that cite files that no longer exist, are past their **Revisit by** date, are disputed, are confirmed but not verified in 180 days, or are still proposed.

## State backends and connectors

- **Assumption:** CO's backend can look up a household by phone only; DC's by guardian email, or by benefit identifier (IC) plus guardian date of birth.
  - **Scope:** CO and DC household lookup
  - **Source:** docs/adr/0020-config-driven-state-backend-adapter.md, "Context" table, row 1 (ADR status: Proposed); `ColoradoSummerEbtCaseService` in apps/connectors/co/src/SEBT.Portal.StatePlugins.CO/ColoradoSummerEbtCaseService.cs (phone only; email and IC+DOB lookups return null); `DcSummerEbtCaseService` in the DC connector repo (email; IC+DOB via `GetHouseholdByGuardian`). Confirmed by staff engineer @morganjweaver against both connectors' code, 2026-11-25.
  - **Status:** confirmed
  - **Last verified:** 2026-11-25

- **Assumption:** Both current state backends return card data inline in the household lookup, and the plugin contract has no per-case card fetch.
  - **Scope:** CO and DC connectors
  - **Source:** docs/adr/0020-config-driven-state-backend-adapter.md, "Consequences", "Deferred options"; CO's `get-account-details` call (`includeCardService` selects full or household-only); DC's `GetHouseholdByGuardian` rows carry `EbtCard*` fields; `ISummerEbtCaseService` has no card method. Confirmed by staff engineer @morganjweaver against both connectors' code, 2026-11-25.
  - **Status:** confirmed
  - **Last verified:** 2026-11-25

- **Assumption:** Household-data requests fan out to state agency APIs that can rate-limit the portal.
  - **Scope:** All states; frontend fetch and refetch policy
  - **Source:** `useHouseholdData` doc comment in apps/portal/src/SEBT.Portal.Web/src/features/household/api/useHouseholdData.ts. No backend documents a rate limit, and neither connector handles HTTP 429. Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

- **Assumption:** State backend health checks report Degraded, never Unhealthy, when the backend is down, so the portal keeps serving; on AWS, ECS replaces tasks that fail the load balancer's `/health` check.
  - **Scope:** All states; health checks
  - **Source:** docs/adr/0026-state-backend-health-checks-report-degraded.md, "Context"; `ColoradoCbmsHealthCheck` in apps/connectors/co/src/SEBT.Portal.StatePlugins.CO/ColoradoCbmsHealthCheck.cs; `DcSqlHealthCheck` in the DC connector repo; `health_check_path` in tofu/modules/sebt_application/main.tf. DC production runs on IIS, with no orchestrator. Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

- **Assumption:** Who owns and operates the per-state REST wrappers long term is undecided; the team operates DC's today.
  - **Scope:** DC wrapper; config-driven adapter
  - **Source:** docs/adr/0020-config-driven-state-backend-adapter.md, "Consequences" (flagged there as an open question). Rejected by tech lead @noxmwalsh, 2026-12-01: on main, the DC connector calls DC's stored procedures directly, and the REST wrapper exists only on a spike branch. A future DC wrapper would be DC's to own; DC already owns the stored procedures and schema, and the connector's SQL files are a test copy DC provided.
  - **Status:** rejected
  - **Last verified:** 2026-12-01

## Colorado (CBMS)

- **Assumption:** CO does not co-load benefits today and will begin co-loading in 2027.
  - **Scope:** CO connector; IAL and self-service rules
  - **Source:** docs/tdd/minimum-ial-determination.md, "Problem Statement / Intent" and "Facts vs. Policy" (TDD superseded, but its facts section is declared still valid); docs/tdd/self-service-rules.md, "CO". Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01
  - **Revisit by:** 2027-01-01

- **Assumption:** A successful CBMS update returns `respCd` `00`, not the `200` shown in the OpenAPI spec.
  - **Scope:** CO address update and card replacement
  - **Source:** `ColoradoAddressUpdateService` class summary in apps/connectors/co/src/SEBT.Portal.StatePlugins.CO/ColoradoAddressUpdateService.cs (`00` observed in UAT). `00` is the CBMS API vendor's design. Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

- **Assumption:** CBMS echoes a per-row request indicator (`StdReqInd`) on enrollment-check responses, so rows can be correlated by index.
  - **Scope:** CO enrollment checker
  - **Source:** `ColoradoEnrollmentCheckService` in apps/connectors/co/src/SEBT.Portal.StatePlugins.CO/ColoradoEnrollmentCheckService.cs, which logs and drops any row returned without one; contradicted by docs/tdd/enrollment-checker.md, "CO: `ColoradoEnrollmentCheckService`" ("CBMS API does not echo a correlation ID"), which is stale. Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

- **Assumption:** CBMS `EligSrc` values are only CBMS or PK (application-based) and DIRC or CDE (streamlined); any other value is unexpected.
  - **Scope:** CO case/application disaggregation
  - **Source:** `EligibilitySourceClassifier` remarks in apps/connectors/co/src/SEBT.Portal.StatePlugins.CO/Cbms/EligibilitySourceClassifier.cs. Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

- **Assumption:** CO's PingOne setup does not force credential re-entry on sign-in. PingOne could be configured to; step-up authentication is a separate client.
  - **Scope:** CO authentication and logout
  - **Source:** docs/adr/0028-oidc-rp-initiated-logout.md, "Context". Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

## DC

- **Assumption:** DC production runs on a single IIS instance with no Redis, so the API caches in memory; only the AWS `dev-dc` environment has Redis.
  - **Scope:** DC deployment; caching and sessions
  - **Source:** docs/adr/0035-aspire-local-dev-orchestrator.md, "Redis is a resource for CO only"; `AddCaching` in apps/portal/src/SEBT.Portal.Infrastructure/Dependencies.cs (in-memory fallback when neither Redis nor OIDC is configured). Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

- **Assumption:** DC's configuration disables address updates and card replacement for co-loaded (SNAP/TANF) cases, so those benefits can't be self-serviced through the portal.
  - **Scope:** DC self-service rules; co-loaded cohort filter
  - **Source:** docs/tdd/self-service-rules.md, "Problem Statement / Intent"; docs/adr/0013-co-loaded-cohort-classification.md, "Context"; `SelfServiceRules` and `CoLoadedCohortFilter` in apps/portal/src/SEBT.Portal.Api/appsettings.dc.example.json. Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

- **Assumption:** DHS has closed DC Summer EBT applications, so DC shows no apply links.
  - **Scope:** DC portal and enrollment checker
  - **Source:** DC-701. Since #773, recorded only as DC's empty `APPLICATION_URL`: `application_url` in tofu/config/dev-dc/variables.tf, and the DC IIS host's `web.config`. May change by program year. Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

## Infrastructure

- **Assumption:** The deployed database is RDS for SQL Server 2022, which doesn't support IAM database authentication, and running ECS tasks never pick up refreshed database credentials.
  - **Scope:** AWS deployments (CO, dev-dc)
  - **Source:** docs/adr/0018-db-credential-rotation-strategy.md, "Context" (ADR status: Proposed). The ADR also says RDS Proxy doesn't support SQL Server 2022; AWS added that support in October 2026. Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

- **Assumption:** All states share a single Smarty vendor account.
  - **Scope:** DC and CO address verification
  - **Source:** Doppler secret sync comment in tofu/modules/sebt_application/main.tf. Rejected by tech lead @noxmwalsh, 2026-12-01: each state has its own Smarty account, and CO plans to replace Smarty.
  - **Status:** rejected
  - **Last verified:** 2026-12-01

## Users

- **Assumption:** CO policy forbids storing PII the portal could decrypt, so a CO household identifier must be resolvable from the JWT alone. DC allows it, since email is DC's household identifier.
  - **Scope:** CO and DC identifier resolution
  - **Source:** docs/adr/0008-oidc-mycolorado-authentication-and-state-auth-context.md, "Decision"; `HouseholdIdentifierResolver` summary in apps/portal/src/SEBT.Portal.Infrastructure/Services/HouseholdIdentifierResolver.cs. Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01

- **Assumption:** Users commonly access the portal from shared machines and networks (library terminals, kiosks, public Wi-Fi).
  - **Scope:** All states; logout and response caching
  - **Source:** docs/adr/0016-cache-busting-api-fetch.md, "Context". Confirmed by tech lead @noxmwalsh, 2026-12-01.
  - **Status:** confirmed
  - **Last verified:** 2026-12-01
