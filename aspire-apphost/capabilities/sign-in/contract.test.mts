import { strict as assert } from "node:assert";
import { describe, it } from "node:test";

import type { AppHostConfig, CoSignIn, SupportedState } from "../../config.mjs";
import { scopeFor } from "../../scope.mjs";
import type { Preflight } from "../requirements.mjs";
import { coMyColoradoOidc } from "./co-mycolorado.mjs";
import { coKeycloakOidc } from "./co.mjs";
import { signInProviderFor } from "./contract.mjs";
import { dcEmailOtp } from "./dc.mjs";

function configFor(
  state: SupportedState,
  coSignIn: CoSignIn,
  statesInGraph: readonly SupportedState[] = [state],
): AppHostConfig {
  return {
    state,
    scope: scopeFor(state, statesInGraph, "SebtPortal"),
    coSignIn,
    sqlPassword: "",
    redisPassword: "",
    dcConnectorPath: "",
    dashboardOtlpEndpoint: undefined,
    useDoppler: true,
  };
}

describe("signInProviderFor", () => {
  it("gives CO the provider that CO_SIGN_IN names", () => {
    assert.equal(signInProviderFor(configFor("co", "keycloak")), coKeycloakOidc);
    assert.equal(signInProviderFor(configFor("co", "mycolorado")), coMyColoradoOidc);
  });

  it("keeps DC and the demo on their own sign-in, whatever CO_SIGN_IN says", () => {
    assert.equal(signInProviderFor(configFor("dc", "mycolorado")), dcEmailOtp);
    assert.equal(signInProviderFor(configFor("demo", "mycolorado")), coKeycloakOidc);
  });
});

describe("coMyColoradoOidc preflight", () => {
  const runsAlone = (config: AppHostConfig): Preflight => {
    const check = coMyColoradoOidc
      .preflight(config)
      .find((preflight) => preflight.description.includes("only state"));
    assert.ok(check, "the preflight checks that CO runs alone");
    return check;
  };

  it("passes when CO is the only state", () => {
    assert.doesNotThrow(() => runsAlone(configFor("co", "mycolorado")).check());
  });

  it("stops a graph with other states, because the portal of CO is not at localhost:3000 there", () => {
    assert.throws(
      () => runsAlone(configFor("co", "mycolorado", ["dc", "co"])).check(),
      (error: Error) => error.message.includes("pnpm aspire:co:myco"),
    );
  });
});
