// The configuration surface of the AppHost.
//
// This module is the one that reads process.env. Thus each value that a developer can
// change is declared here, with its default. A resource module gets the resolved
// configuration, and it does not read the environment.
//
// The launch command selects the states, and the run time does not. The commands are
// `pnpm aspire:dc`, `pnpm aspire:co`, `pnpm aspire:demo`, and `pnpm aspire:all`. STATE
// decides which resources exist, and Aspire composes the resource graph one time at
// start. Thus a new state needs a new start of the AppHost.

import { existsSync } from "node:fs";
import { resolve } from "node:path";

import { scopeFor } from "./scope.mjs";
import type { StateScope } from "./scope.mjs";

export type SupportedState = "dc" | "co" | "demo";
export type CoSignIn = "keycloak" | "mycolorado";

export const supportedStates: readonly SupportedState[] = ["dc", "co", "demo"];

// The demo reuses CO's Redis, Keycloak and plugin build, whose names would collide in one graph.
const statesInAll: readonly SupportedState[] = ["dc", "co"];

/** The state whose connector each state runs. The demo has none of its own; it runs CO's on mock data. */
export const connectorStateFor: Record<SupportedState, "dc" | "co"> = {
  dc: "dc",
  co: "co",
  demo: "co",
};

/** The portal's database for each state. The demo wipes every user on start, so it keeps to its own. */
export const portalDatabaseFor: Record<SupportedState, string> = {
  dc: "SebtPortal",
  co: "SebtPortal",
  demo: "SebtPortalDemo",
};

/** The repository root, from the aspire-apphost directory. */
export const repoRoot = resolve(import.meta.dirname, "..");

/** The Doppler project that holds local development secrets. A team with its own project changes this. */
export const dopplerProject = "safety-net-sebt-self-service-portal";

/** The only Doppler environment the AppHost loads, so deployed keys never reach a laptop. */
export const dopplerEnvironment = "local";

export interface AppHostConfig {
  /** The state that this configuration describes. */
  state: SupportedState;
  /** The names and values that keep this state apart from the others in one graph. */
  scope: StateScope;
  /**
   * The SA password for the 2 SQL Server instances. It agrees with compose.yaml and
   * appsettings.json. A deployed environment does not use it.
   */
  sqlPassword: string;
  /** Aspire needs authentication for Redis. Compose runs Redis with no authentication. */
  redisPassword: string;
  /**
   * The checkout of the DC connector, which is outside this repository. It holds
   * Dockerfile.seed and scripts/sql.
   */
  dcConnectorPath: string;
  /**
   * The address where the dashboard accepts OTLP. Aspire sets it from the launch profile
   * in aspire.config.json. Thus the value is absent when the AppHost runs with no launch
   * profile. The value is optional and it has no default, because an incorrect address is
   * worse than no address.
   */
  dashboardOtlpEndpoint: string | undefined;
  /** Whether to load secrets from Doppler when this repo is set up for it. USE_DOPPLER=false turns it off. */
  useDoppler: boolean;
  /** The OIDC provider for CO sign-in: the local Keycloak realm, or the MyColorado dev environment. CO_SIGN_IN selects it. */
  coSignIn: CoSignIn;
}

/** Reads USE_DOPPLER: unset or empty uses Doppler when it is set up, and `false` or `0` turns it off. */
export function parseUseDoppler(raw: string | undefined): boolean {
  const value = (raw ?? "").trim().toLowerCase();

  if (value === "") {
    return true;
  }
  if (value === "false" || value === "0") {
    return false;
  }

  throw new Error(
    `USE_DOPPLER must be false or 0 to turn Doppler off, or unset to use Doppler when it is set up, but was '${raw}'.`,
  );
}

/** Reads CO_SIGN_IN: unset, empty, or `keycloak` selects Keycloak, and `mycolorado` selects the MyColorado dev environment. */
export function parseCoSignIn(raw: string | undefined): CoSignIn {
  const value = (raw ?? "").trim().toLowerCase();

  if (value === "" || value === "keycloak") {
    return "keycloak";
  }
  if (value === "mycolorado") {
    return "mycolorado";
  }

  throw new Error(
    `CO_SIGN_IN must be 'keycloak' or 'mycolorado', but was '${raw}'.`,
  );
}

/** Unset means dc. `all` means DC and CO, side by side. */
export function parseStates(raw: string | undefined): readonly SupportedState[] {
  // The default is dc. This agrees with `${STATE:-dc}` in compose.yaml and with
  // `pnpm dev`.
  const requested = (raw ?? "dc").trim().toLowerCase();

  if (requested === "all") {
    return statesInAll;
  }
  if (!supportedStates.includes(requested as SupportedState)) {
    throw new Error(
      `Unsupported STATE '${requested}'. Supported values: ${[...supportedStates, "all"].join(", ")}.`,
    );
  }

  return [requested as SupportedState];
}

function resolveDcConnectorPath(state: SupportedState): string {
  const path =
    process.env.DC_CONNECTOR_PATH ??
    resolve(repoRoot, "..", "sebt-self-service-portal-dc-connector");

  // DC is the state that needs the checkout. Thus CO must not fail when the checkout is
  // absent.
  if (state === "dc" && !existsSync(path)) {
    throw new Error(
      `DC connector checkout not found at '${path}'. Clone it beside this repo, or set DC_CONNECTOR_PATH.`,
    );
  }

  return path;
}

export function loadConfigs(): AppHostConfig[] {
  const states = parseStates(process.env.STATE);

  return states.map((state) => ({
    state,
    scope: scopeFor(state, states, portalDatabaseFor[state]),
    sqlPassword: process.env.MSSQL_SA_PASSWORD ?? "YourStrong@Passw0rd",
    redisPassword: process.env.REDIS_PASSWORD ?? "LocalDevRedis1!",
    dcConnectorPath: resolveDcConnectorPath(state),
    dashboardOtlpEndpoint: process.env.ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL,
    useDoppler: parseUseDoppler(process.env.USE_DOPPLER),
    coSignIn: parseCoSignIn(process.env.CO_SIGN_IN),
  }));
}
