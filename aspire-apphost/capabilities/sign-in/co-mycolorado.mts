// CO sign-in against the MyColorado dev environment, a PingOne tenant. Unlike Keycloak,
// the IdP is remote, so this provider makes no resource and gives only settings.
// `pnpm aspire:co:myco` selects it. Read docs/adr/0008-oidc-mycolorado-authentication-and-state-auth-context.md.

import type { AppHostConfig } from "../../config.mjs";
import { portAvailable } from "../port-available.mjs";
import type { Preflight, Requirements } from "../requirements.mjs";
import type { SignInCapability, SignInProvider } from "./contract.mjs";

/** The same discovery document that tofu/config/dev-co gives the deployed dev environment. */
const discoveryEndpoint =
  "https://auth.pingone.com/e8e64475-39e1-43de-964b-3bc2e835a2f5/as/.well-known/openid-configuration";

/** The origin of the IdP, which the Content Security Policy of the portal must allow. */
const issuerOrigin = "https://auth.pingone.com";

/** PingOne accepts registered redirect URIs only, and localhost:3000/callback is the local one. */
const portalPort = 3000;

const callbackRedirectUri = `http://localhost:${portalPort}/callback`;

function provision(): Promise<SignInCapability> {
  return Promise.resolve({
    requirements: {
      settings: [
        {
          key: "Oidc__DiscoveryEndpoint",
          value: discoveryEndpoint,
          why: "Where the API reads the OIDC metadata of the MyColorado dev tenant.",
        },
        {
          key: "Oidc__StepUp__DiscoveryEndpoint",
          value: discoveryEndpoint,
          why: "The step-up reauthentication uses the same tenant.",
        },
        // The same claim names that tofu/config/dev-co gives the deployed dev environment.
        {
          key: "Oidc__VerificationClaims__LevelClaimName",
          value: "socureIdVerificationLevel",
          why: "The API refuses to start with OIDC on and no verification level claim name.",
        },
        {
          key: "Oidc__VerificationClaims__DateClaimName",
          value: "socureIdVerificationDate",
          why: "The API refuses to start with OIDC on and no verification date claim name.",
        },
        {
          key: "Oidc__VerificationClaims__FallbackLevelClaimName",
          value: "myCoIdVerificationLevel",
          why: "The level claim that the API reads when the token has no Socure level.",
        },
        {
          key: "Oidc__VerificationClaims__FallbackDateClaimName",
          value: "myCoIdVerificationDate",
          why: "The date claim that the API reads when the token has no Socure date.",
        },
      ],
      // Nothing to wait for. The IdP is not a resource of this graph.
      waits: [],
    },
    bindPortal,
  });
}

function bindPortal(): Promise<Requirements> {
  return Promise.resolve({
    settings: [
      {
        key: "Oidc__CallbackRedirectUri",
        value: callbackRedirectUri,
        why: "The redirect URI that the dev client registers.",
      },
      // The API falls back to the callback above only when this key is null, so a value
      // in a developer's appsettings file would otherwise win.
      {
        key: "Oidc__StepUp__RedirectUri",
        value: callbackRedirectUri,
        why: "Step-up returns to the same registered callback.",
      },
    ],
    portalSettings: [
      {
        key: "OIDC_ISSUER_ORIGIN",
        value: issuerOrigin,
        why: "Widens the Content Security Policy of the portal to the origin of the IdP.",
      },
    ],
    waits: [],
  });
}

/** In a graph with other states, the portal of CO answers at co.localhost, which the dev client does not register. */
function runsAlone(config: AppHostConfig): Preflight {
  return {
    description: "CO is the only state in the graph",
    check: () => {
      if (config.scope.sharesGraph) {
        throw new Error(
          `MyColorado sign-in needs the portal at http://localhost:${portalPort}, which STATE=all does not give. Run \`pnpm aspire:co:myco\`, or unset CO_SIGN_IN.`,
        );
      }
    },
  };
}

export const coMyColoradoOidc: SignInProvider = {
  name: "OIDC via the MyColorado dev environment",
  signInHint: `Sign in with a MyColorado dev test account. The portal runs at http://localhost:${portalPort}, the port that the dev client registers.`,
  preflight: (config) => [
    runsAlone(config),
    portAvailable(
      portalPort,
      "Stop the process that holds it, often a `pnpm dev:co` or another AppHost, or run `pnpm aspire:co` for Keycloak.",
    ),
  ],
  portalPort,
  provision,
};
