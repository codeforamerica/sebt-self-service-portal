import { strict as assert } from "node:assert";
import { describe, it } from "node:test";

import { parseStates, parseUseDoppler } from "./config.mjs";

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

describe("parseStates", () => {
  it("defaults to dc when STATE is unset", () => {
    assert.deepEqual(parseStates(undefined), ["dc"]);
  });
  for (const [raw, expected] of [["dc", ["dc"]], ["CO", ["co"]], ["all", ["dc", "co"]], [" ALL ", ["dc", "co"]]] as const) {
    it(`reads '${raw}'`, () => {
      assert.deepEqual(parseStates(raw), expected);
    });
  }
  it("rejects an unknown state and names the accepted values", () => {
    assert.throws(
      () => parseStates("tx"),
      (error: Error) => error.message.includes("'tx'") && /dc, co, all/.test(error.message),
    );
  });
});
