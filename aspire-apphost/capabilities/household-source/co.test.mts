import { strict as assert } from "node:assert";
import { describe, it } from "node:test";

import type { ConfigSetting } from "../requirements.mjs";
import { coHouseholdMessage, coHouseholdSettings } from "./co-settings.mjs";

const phoneOverrideKey = "DevelopmentPhoneOverride__Phone";

function settingFor(settings: ConfigSetting[], key: string): ConfigSetting | undefined {
  return settings.find((setting) => setting.key === key);
}

describe("coHouseholdSettings with Keycloak sign-in and no appsettings.co.json", () => {
  const settings = coHouseholdSettings(false, "keycloak");

  it("turns on both mock flags", () => {
    assert.equal(settingFor(settings, "FeatureManagement__use_mock_household_data")?.value, "true");
    assert.equal(settingFor(settings, "FeatureManagement__use_mock_cbms_responses")?.value, "true");
  });

  it("clears the development phone override", () => {
    const override = settingFor(settings, phoneOverrideKey);
    assert.equal(override?.value, "");
    assert.equal(override?.kind, "neutralize");
  });
});

describe("coHouseholdSettings with MyColorado sign-in and no appsettings.co.json", () => {
  const settings = coHouseholdSettings(false, "mycolorado");

  it("turns on both mock flags", () => {
    assert.equal(settingFor(settings, "FeatureManagement__use_mock_household_data")?.value, "true");
    assert.equal(settingFor(settings, "FeatureManagement__use_mock_cbms_responses")?.value, "true");
  });

  it("leaves the development phone override alone, so it can pick a mock household", () => {
    assert.equal(settingFor(settings, phoneOverrideKey), undefined);
  });
});

describe("coHouseholdSettings with appsettings.co.json", () => {
  const settings = coHouseholdSettings(true, "keycloak");

  it("leaves the mock flags to the file", () => {
    assert.ok(!settings.some((setting) => setting.key.startsWith("FeatureManagement__")));
  });

  it("leaves the development phone override to the file", () => {
    assert.equal(settingFor(settings, phoneOverrideKey), undefined);
  });
});

for (const hasLocalSettings of [false, true]) {
  describe(`coHouseholdSettings when hasLocalSettings is ${hasLocalSettings}`, () => {
    const settings = coHouseholdSettings(hasLocalSettings, "keycloak");

    it("seeds the core and card-status personas and looks them up by phone", () => {
      assert.equal(settingFor(settings, "Seeding__ScenarioSets__0")?.value, "core");
      assert.equal(settingFor(settings, "Seeding__ScenarioSets__1")?.value, "card-status");
      assert.equal(settingFor(settings, "StateHouseholdId__PreferredHouseholdIdTypes__0")?.value, "Phone");
    });

    it("says why each setting is there", () => {
      for (const setting of settings) {
        assert.ok(setting.why.trim().length > 0, `${setting.key} has an empty why`);
      }
    });
  });

  describe(`coHouseholdMessage when hasLocalSettings is ${hasLocalSettings}`, () => {
    const message = coHouseholdMessage(hasLocalSettings);

    it("names the file and the settings that choose the household data", () => {
      for (const expected of [
        "appsettings.co.json",
        "use_mock_household_data",
        "use_mock_cbms_responses",
        "DevelopmentPhoneOverride",
      ]) {
        assert.ok(message.includes(expected), `message does not mention ${expected}`);
      }
    });
  });
}

describe("coHouseholdMessage without appsettings.co.json", () => {
  it("names the example file to copy", () => {
    assert.ok(coHouseholdMessage(false).includes("appsettings.co.example.json"));
  });
});
