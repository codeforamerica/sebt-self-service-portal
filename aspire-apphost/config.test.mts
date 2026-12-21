import { strict as assert } from "node:assert";
import { describe, it } from "node:test";

import { loadConfigs, parseStates, parseUseDoppler, portalDatabaseFor } from "./config.mjs";

describe("parseUseDoppler", () => {
  it("uses Doppler when USE_DOPPLER is unset or empty", () => {
    assert.equal(parseUseDoppler(undefined), true);
    assert.equal(parseUseDoppler(""), true);
  });

  for (const value of ["false", "FALSE", "0", " false "]) {
    it(`turns Doppler off for '${value}'`, () => {
      assert.equal(parseUseDoppler(value), false);
    });
  }

  for (const value of ["true", "maybe"]) {
    it(`rejects '${value}' and names the accepted value`, () => {
      assert.throws(
        () => parseUseDoppler(value),
        (error: Error) =>
          /USE_DOPPLER/.test(error.message) &&
          error.message.includes(`'${value}'`) &&
          /false/.test(error.message),
      );
    });
  }
});

describe("portalDatabaseFor", () => {
  it("keeps the demo, which wipes every user on start, out of the database DC and CO share", () => {
    assert.notEqual(portalDatabaseFor.demo, portalDatabaseFor.dc);
    assert.notEqual(portalDatabaseFor.demo, portalDatabaseFor.co);
  });
});

describe("parseStates", () => {
  it("defaults to dc when STATE is unset", () => {
    assert.deepEqual(parseStates(undefined), ["dc"]);
  });
  for (const [raw, expected] of [["dc", ["dc"]], ["CO", ["co"]], ["demo", ["demo"]], ["all", ["dc", "co"]], [" ALL ", ["dc", "co"]]] as const) {
    it(`reads '${raw}'`, () => {
      assert.deepEqual(parseStates(raw), expected);
    });
  }
  it("leaves the demo out of all, because it reuses the resources CO names", () => {
    assert.ok(!parseStates("all").includes("demo"));
  });
  it("rejects an unknown state and names the accepted values", () => {
    assert.throws(
      () => parseStates("tx"),
      (error: Error) => error.message.includes("'tx'") && /dc, co, demo, all/.test(error.message),
    );
  });
});

describe("loadConfigs", () => {
  it("gives a demo run alone the demo's own portal database", () => {
    const savedState = process.env.STATE;
    process.env.STATE = "demo";
    try {
      const [config] = loadConfigs();
      assert.equal(config.scope.portalDatabaseName, portalDatabaseFor.demo);
    } finally {
      if (savedState === undefined) {
        delete process.env.STATE;
      } else {
        process.env.STATE = savedState;
      }
    }
  });
});
