// The demo reads households the way CO does, and it also starts fresh on every start of
// the API, as the deployed demo does (tofu/config/dev-demo).

import type {
  HouseholdSourceCapability,
  HouseholdSourceContext,
  HouseholdSourceProvider,
} from "./contract.mjs";
import { coMockCbms } from "./co.mjs";

async function provision(
  context: HouseholdSourceContext,
): Promise<HouseholdSourceCapability> {
  const co = await coMockCbms.provision(context);
  return {
    requirements: {
      ...co.requirements,
      settings: [
        ...co.requirements.settings,
        {
          key: "Seeding__ClearDataOnStartup",
          value: "true",
          why: "Deletes every user on start, including ones a Keycloak login made, so a restart also clears card requests and other changes.",
        },
      ],
    },
  };
}

export const demoMockCbms: HouseholdSourceProvider = {
  ...coMockCbms,
  provision,
};
