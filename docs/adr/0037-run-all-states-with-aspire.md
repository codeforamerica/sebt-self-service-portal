# 37. Run all supported states in one local Aspire graph

Date: 2026-12-08

## Status

Proposed. Amends [ADR 0035](0035-aspire-local-dev-orchestrator.md) for SEBT-762.

## Context

ADR 0035 rejected `withExplicitStart()` in a combined graph because idle resources would clutter the dashboard during single-state development. Running both states lets developers test the same change in the DC and Colorado portals and enrollment checkers side by side. The apps need separate ports and Next.js build directories. Generators still write to shared files, and each portal needs its own hostname because browsers scope cookies by host.

## Decision

### Launch selection

- **`pnpm aspire:all`** sets `STATE=all` and composes every supported state in one graph and dashboard.
- **`pnpm aspire:dc` and `pnpm aspire:co`** compose only the requested state with unprefixed application resource names such as `api` and `web`.

### Resource scoping in all-states mode

- `StateScope` prefixes application resource names with the state code, as in `dc-api`.
- Each API connects to its own `SebtPortal_<state>` database, gets a unique HTTP port, and writes to its own rolling log file.
- The AppHost sets `BuildFrontend=false` on each API so MSBuild skips the production portal build. It sets `NEXT_DIST_DIR=.next-dev-<state>` on both web apps.
- Portals use `<state>.localhost` to isolate cookies. The checker's link to the portal uses that hostname, as do Colorado's Keycloak redirect and API callback.
- Each checker runs `pnpm run build` followed by `next start` so both checkers can run from the same source directory.

### Startup order

The AppHost composes DC before Colorado. Each state's connector build after the first waits for the previous state's checker to return HTTP 200 at `/`. This prevents concurrent builds of the shared plugin contract, which caused `MSB4018`.

Within each state of the all-states graph, the portal waits for the API's `/health` check. The checker waits for the portal to serve its generated theme stylesheet so the portal's generators finish writing shared design-system files before the checker build runs its generators.

## Consequences

- If DC's checker never becomes healthy, Colorado's connector build and its dependent resources keep waiting.
- Under `pnpm aspire:all`, portals keep hot reload and checker edits require a fresh build.

## Follow-ups

- Investigate intermittent macOS `dotnet` crashes (`SIGSEGV` in `libcoreclr.dylib`) during connector builds and API starts.
- When adding a state, update `include` for its generated types and `exclude` for its `.next-dev-<state>` directory in both web apps' `tsconfig.json` files.
