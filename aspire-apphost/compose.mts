// How the resource graph is put together.
//
// This is separate from ./apphost.mts, which is the entry point and holds no wiring.
// Thus one file answers the question of what the graph contains, and a second file
// answers the question of how it starts. A later test can also call `composeGraph` with
// a builder of its own.

import type {
  DistributedApplicationBuilder,
  ExecutableResource,
  NextJsAppResource,
  ProjectResource,
} from "./.aspire/modules/aspire.mjs";
import { cacheProviderFor } from "./capabilities/cache/contract.mjs";
import type { CacheProvider } from "./capabilities/cache/contract.mjs";
import { connectorBuildProviderFor } from "./capabilities/connector-build/contract.mjs";
import type { ConnectorBuildProvider } from "./capabilities/connector-build/contract.mjs";
import { householdSourceProviderFor } from "./capabilities/household-source/contract.mjs";
import type { HouseholdSourceProvider } from "./capabilities/household-source/contract.mjs";
import type { DeveloperSecrets } from "./capabilities/developer-secrets/doppler.mjs";
import {
  assertNoCapabilityOverlap,
  assertSignInSecrets,
  jwtSecretKey,
  routeSecrets,
  secretsForState,
} from "./capabilities/developer-secrets/routing.mjs";
import type { RoutedSecrets } from "./capabilities/developer-secrets/routing.mjs";
import {
  developerSecretSettings,
  settingsForState,
} from "./capabilities/developer-secrets/settings.mjs";
import type { DeveloperSecretSettings } from "./capabilities/developer-secrets/settings.mjs";
import {
  applyRequirements,
  runPreflight,
} from "./capabilities/requirements.mjs";
import type {
  CapabilityTargets,
  Requirements,
} from "./capabilities/requirements.mjs";
import { signInProviderFor } from "./capabilities/sign-in/contract.mjs";
import type { SignInProvider } from "./capabilities/sign-in/contract.mjs";
import { telemetryProviderFor } from "./capabilities/telemetry/contract.mjs";
import type { TelemetryProvider } from "./capabilities/telemetry/contract.mjs";
import type { AppHostConfig } from "./config.mjs";
import {
  addApi,
  addChecker,
  addPortal,
  addWorkspaceInstall,
} from "./shared/apps.mjs";
import { addPortalDatabase, addSqlServer } from "./shared/database.mjs";
import type { SqlServer } from "./shared/database.mjs";

/** The provider that answers each capability, for one state. */
export interface StateCapabilities {
  cache: CacheProvider;
  connectorBuild: ConnectorBuildProvider;
  householdSource: HouseholdSourceProvider;
  signIn: SignInProvider;
  telemetry: TelemetryProvider;
}

export function capabilitiesFor(config: AppHostConfig): StateCapabilities {
  const { state } = config;
  return {
    cache: cacheProviderFor(state),
    connectorBuild: connectorBuildProviderFor(state),
    householdSource: householdSourceProviderFor(state),
    signIn: signInProviderFor(config),
    telemetry: telemetryProviderFor(state),
  };
}

/** Prints how this state answers each capability, and what a developer does with it. */
export function announceCapabilities(config: AppHostConfig): void {
  const { cache, connectorBuild, householdSource, signIn, telemetry } =
    capabilitiesFor(config);
  console.log(`[cache] ${cache.name}. ${cache.cacheHint}`);
  console.log(`[connector-build] ${connectorBuild.name}. ${connectorBuild.buildHint}`);
  console.log(`[household-source] ${householdSource.name}. ${householdSource.dataHint}`);
  console.log(`[sign-in] ${signIn.name}. ${signIn.signInHint}`);
  console.log(`[telemetry] ${telemetry.name}. ${telemetry.telemetryHint}`);
}

/**
 * Runs the host obligations of each capability.
 *
 * This runs before the builder exists. Thus an unsatisfied obligation costs one second,
 * and it does not give a graph that is half started.
 */
export async function runCapabilityPreflight(
  config: AppHostConfig,
): Promise<void> {
  const { cache, connectorBuild, householdSource, signIn, telemetry } =
    capabilitiesFor(config);
  await runPreflight("cache", cache.preflight(config));
  await runPreflight("connector-build", connectorBuild.preflight(config));
  await runPreflight("household-source", householdSource.preflight(config));
  await runPreflight("sign-in", signIn.preflight(config));
  await runPreflight("telemetry", telemetry.preflight(config));
}

/** The resources of one state that a later state in the same graph can refer to. */
interface StateGraph {
  api: ProjectResource;
  /** The portal application. */
  web: NextJsAppResource;
  /** The public enrollment checker. Each state deploys it. */
  checker: NextJsAppResource;
}

/** The resources that every state in the graph uses, made one time. */
interface GraphWideResources {
  /** The secrets of every state in the graph. Each state takes its own with secretsForState. */
  routed: RoutedSecrets;
  secretSettings: DeveloperSecretSettings;
  sqlServer: SqlServer;
  workspaceInstall: ExecutableResource;
}

/** Makes the shared resources one time, and then the resources of each state in order. */
export async function composeGraph(
  builder: DistributedApplicationBuilder,
  configs: readonly AppHostConfig[],
  developerSecrets: DeveloperSecrets,
): Promise<void> {
  const routed = routeDeveloperSecrets(developerSecrets, configs);
  for (const config of configs) {
    assertSignInSecrets(developerSecrets, secretsForState(routed, config), config);
  }

  const shared: GraphWideResources = {
    routed,
    secretSettings: await developerSecretSettings(builder, routed),
    sqlServer: await addSqlServer(builder, configs[0]),
    workspaceInstall: await addWorkspaceInstall(builder),
  };

  let previous: StateGraph | undefined;
  for (const config of configs) {
    previous = await composeState(builder, config, shared, previous);
  }
}

/**
 * Makes the resources of one state and discharges what each capability needs.
 *
 * Each part of a state is a capability, so there is no switch on the state here.
 */
async function composeState(
  builder: DistributedApplicationBuilder,
  config: AppHostConfig,
  shared: GraphWideResources,
  previous: StateGraph | undefined,
): Promise<StateGraph> {
  const { cache, connectorBuild, householdSource, signIn, telemetry } =
    capabilitiesFor(config);

  if (config.scope.sharesGraph) {
    console.log(`[${config.state}] composing`);
  }

  // Each key a capability sets, so the Doppler secrets can be checked against them.
  const capabilityKeys: string[] = [];
  const apply = async (
    targets: CapabilityTargets,
    capability: string,
    requirements: Requirements,
  ): Promise<void> => {
    for (const setting of [...requirements.settings, ...(requirements.portalSettings ?? [])]) {
      capabilityKeys.push(setting.key);
    }
    await applyRequirements(targets, capability, requirements);
  };

  const routed = secretsForState(shared.routed, config);
  const secretSettings = settingsForState(shared.secretSettings, routed);

  const database = await addPortalDatabase(shared.sqlServer, config);
  const api = await addApi(builder, config, database, {
    jwtSecretSupplied: secretSettings.api.some((setting) => setting.key === jwtSecretKey),
  });

  const cacheCapability = await cache.provision({ builder, config });
  await apply({ api }, "cache", cacheCapability.requirements);

  const connectorBuildCapability = await connectorBuild.provision({
    builder,
    config,
    // The checker is the last resource of a state, so this state starts after the one before it.
    startAfter: previous ? [previous.checker] : [],
  });
  await apply(
    { api },
    "connector-build",
    connectorBuildCapability.requirements,
  );

  const householdSourceCapability = await householdSource.provision({
    builder,
    config,
    saPassword: database.saPassword,
  });
  await apply(
    { api },
    "household-source",
    householdSourceCapability.requirements,
  );

  const signInCapability = await signIn.provision({ builder, config });
  await apply({ api }, "sign-in", signInCapability.requirements);

  const web = await addPortal(builder, config, api, shared.workspaceInstall, {
    portalPort: signIn.portalPort,
  });
  const checker = await addChecker(
    builder,
    config,
    api,
    web,
    shared.workspaceInstall,
  );

  // Telemetry comes after the applications, because all 3 of them export.
  const telemetryCapability = await telemetry.provision({
    config,
    api,
    web,
    checker,
  });
  await apply({ api }, "telemetry", telemetryCapability.requirements);

  // This is last, because it is the one part of the wiring that reads the endpoint of
  // the portal. The IdP of CO redirects back to that endpoint. Keycloak takes any port, and
  // MyColorado accepts registered ports only, so its provider sets portalPort.
  if (signInCapability.bindPortal) {
    await apply(
      { api, portal: web },
      "sign-in portal binding",
      await signInCapability.bindPortal(web),
    );
  }

  // After every capability, so the check sees each key they set.
  if (secretSettings.api.length + secretSettings.web.length > 0) {
    assertNoCapabilityOverlap(routed, capabilityKeys);
    await applyRequirements({ api, portal: web }, "developer-secrets", {
      settings: secretSettings.api,
      portalSettings: secretSettings.web,
      waits: [],
    });
  }

  return { api, web, checker };
}

function routeDeveloperSecrets(
  developerSecrets: DeveloperSecrets,
  configs: readonly AppHostConfig[],
): RoutedSecrets {
  if (developerSecrets.source !== "doppler") {
    return { api: [], web: [], notForwarded: [] };
  }

  const routed = routeSecrets(developerSecrets.values, configs);
  if (routed.notForwarded.length > 0) {
    console.log(
      `[secrets] Doppler keys not forwarded (add them to capabilities/developer-secrets/routing.mts to use them): ${routed.notForwarded.join(", ")}`,
    );
  }
  return routed;
}
