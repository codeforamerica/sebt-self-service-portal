import { strict as assert } from "node:assert";
import { describe, it } from "node:test";

import type { ConfigSetting } from "../requirements.mjs";
import { demoHouseholdSettings } from "./demo.mjs";

function settingFor(settings: ConfigSetting[], key: string): ConfigSetting | undefined {
  return settings.find((setting) => setting.key === key);
}

describe("demoHouseholdSettings", () => {
  const settings = demoHouseholdSettings();

  it("turns on both mock flags", () => {
    assert.equal(settingFor(settings, "FeatureManagement__use_mock_household_data")?.value, "true");
    assert.equal(settingFor(settings, "FeatureManagement__use_mock_cbms_responses")?.value, "true");
  });

  it("clears the development phone override", () => {
    const override = settingFor(settings, "DevelopmentPhoneOverride__Phone");
    assert.equal(override?.value, "");
    assert.equal(override?.kind, "neutralize");
  });

  it("clears data on every start of the API", () => {
    assert.equal(settingFor(settings, "Seeding__ClearDataOnStartup")?.value, "true");
  });

  it("says why each setting is there", () => {
    for (const setting of settings) {
      assert.ok(setting.why.trim().length > 0, `${setting.key} has an empty why`);
    }
  });
});
