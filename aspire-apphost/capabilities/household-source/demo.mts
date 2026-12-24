// The demo reads CO's mock households, and it also starts fresh on every start of the API,
// as the deployed demo does (tofu/config/dev-demo). Its API reads appsettings.demo.json,
// so appsettings.co.json never chooses its household data.

import type { ConfigSetting } from "../requirements.mjs";
import { coHouseholdSettings } from "./co-settings.mjs";
import type {
  HouseholdSourceCapability,
  HouseholdSourceProvider,
} from "./contract.mjs";

export function demoHouseholdSettings(): ConfigSetting[] {
  return [
    ...coHouseholdSettings(false, "keycloak"),
    {
      key: "Seeding__ClearDataOnStartup",
      value: "true",
      why: "Deletes every user on start, including ones a Keycloak login made, so a restart also clears card requests and other changes.",
    },
  ];
}

// The context is not in the parameter list, because this provider needs nothing from it.
// The type of HouseholdSourceProvider still accepts this function.
function provision(): Promise<HouseholdSourceCapability> {
  return Promise.resolve({
    requirements: {
      settings: demoHouseholdSettings(),
      // Nothing to wait for. The mock data is in the process of the API.
      waits: [],
    },
  });
}

export const demoMockCbms: HouseholdSourceProvider = {
  name: "mock CBMS, in the process of the API",
  dataHint:
    "Households come from MockHouseholdRepository.SeedMockData; the phone claim of a user of the realm selects one of them.",
  // No resource and no file. Thus there is no obligation on the host machine.
  preflight: () => [],
  provision,
};
