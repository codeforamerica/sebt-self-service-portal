// CO has no local stand-in for CBMS, so this capability makes no resource. A developer's
// appsettings.co.json chooses between mock data and the CBMS UAT environment. Without
// that file, this capability turns the mocks on so a fresh checkout still has households.
//
// This is the smallest shape that a provider can have. It shows that a capability is
// about the requirement, and not about the infrastructure: CO answers the same question
// as DC, and it answers it with configuration alone.

import { existsSync } from "node:fs";
import { resolve } from "node:path";

import { repoRoot } from "../../config.mjs";
import { notifyDashboard } from "../dashboard-notification.mjs";
import { coHouseholdMessage, coHouseholdSettings } from "./co-settings.mjs";
import type {
  HouseholdSourceCapability,
  HouseholdSourceContext,
  HouseholdSourceProvider,
} from "./contract.mjs";

/** The developer's own CO settings. It is gitignored, so only some checkouts have it. */
const localSettingsFile = resolve(
  repoRoot,
  "apps/portal/src/SEBT.Portal.Api/appsettings.co.json",
);

async function provision({
  builder,
  config,
}: HouseholdSourceContext): Promise<HouseholdSourceCapability> {
  const hasLocalSettings = existsSync(localSettingsFile);
  const message = coHouseholdMessage(hasLocalSettings);
  console.log(`[household-source] ${message}`);
  await notifyDashboard(builder, "Household data", message);

  return {
    requirements: {
      settings: coHouseholdSettings(hasLocalSettings, config.coSignIn),
      // Nothing to wait for. The mock data is in the process of the API, and CBMS UAT
      // is not a resource of this graph.
      waits: [],
    },
  };
}

export const coHouseholdSource: HouseholdSourceProvider = {
  name: "appsettings.co.json, or mock data in the process of the API",
  dataHint:
    "appsettings.co.json chooses mock data or the CBMS UAT environment when it exists; without it, households come from MockHouseholdRepository.SeedMockData.",
  // No resource, and a missing settings file is a supported case. Thus there is no
  // obligation on the host machine. This list is empty by design, and not by omission.
  preflight: () => [],
  provision,
};
