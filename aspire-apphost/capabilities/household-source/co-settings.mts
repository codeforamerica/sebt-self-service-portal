// Kept apart from co.mts, whose dashboard notification loads the generated Aspire SDK, so
// these tests run on a checkout that has never run Aspire.

import type { CoSignIn } from "../../config.mjs";
import type { ConfigSetting } from "../requirements.mjs";

/**
 * The settings the API needs for CO household data. Aspire's env vars outrank
 * appsettings.co.json, so when that file exists the mock choices are left to it.
 */
export function coHouseholdSettings(
  hasLocalSettings: boolean,
  signIn: CoSignIn,
): ConfigSetting[] {
  const settings: ConfigSetting[] = [
    {
      key: "Seeding__ScenarioSets__0",
      value: "core",
      why: "Loads the baseline personas. Card status is a separate set.",
    },
    {
      key: "Seeding__ScenarioSets__1",
      value: "card-status",
      why: "Loads the frozen, undeliverable, active, and related card personas.",
    },
    // appsettings.co.example.json sets Phone, and the base appsettings.json sets
    // Email. Email cannot resolve after an OIDC login, because that login stores a
    // user with no email and HouseholdIdentifierResolver reads an email from the user
    // record alone. Phone comes from the token, and the fixture users of the realm
    // carry the phones of the co-loaded and co-active mock households.
    {
      key: "StateHouseholdId__PreferredHouseholdIdTypes__0",
      value: "Phone",
      why: "The key that the portal looks a household up by. Only Phone resolves for a user who signed in through OIDC.",
    },
  ];

  if (hasLocalSettings) {
    return settings;
  }

  settings.push(
    {
      key: "FeatureManagement__use_mock_household_data",
      value: "true",
      why: "Sends the household reads and writes of the portal to MockHouseholdRepository.",
    },
    // use_mock_household_data belongs to the portal, and use_mock_cbms_responses to the
    // CO connector. Without this one, the connector's co-cbms-api-ping health check
    // reports Degraded on a checkout that has no CBMS credentials.
    {
      key: "FeatureManagement__use_mock_cbms_responses",
      value: "true",
      why: "Stops the CO connector from asking for CBMS credentials that a local checkout does not have.",
    },
  );

  if (signIn === "keycloak") {
    settings.push({
      key: "DevelopmentPhoneOverride__Phone",
      value: "",
      why: "The mock households match the phones of the realm's fixture users, and an override would load a household the signed-in user does not own.",
      kind: "neutralize",
    });
  }
  return settings;
}

/** Tells the developer where the choice of household data lives. */
export function coHouseholdMessage(hasLocalSettings: boolean): string {
  if (hasLocalSettings) {
    return (
      "Household data comes from appsettings.co.json. Set use_mock_household_data and " +
      "use_mock_cbms_responses to false for the CBMS UAT environment, or set " +
      "use_mock_household_data to true for mock data. DevelopmentPhoneOverride:Phone " +
      "picks the account to load."
    );
  }

  return (
    "Using mock household data. To use the CBMS UAT environment, copy " +
    "appsettings.co.example.json to appsettings.co.json and set use_mock_household_data " +
    "and use_mock_cbms_responses to false. DevelopmentPhoneOverride:Phone picks the " +
    "account to load."
  );
}
