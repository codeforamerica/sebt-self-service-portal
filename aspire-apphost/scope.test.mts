import { strict as assert } from "node:assert";
import { describe, it } from "node:test";

import { scopeFor } from "./scope.mjs";

describe("scopeFor, one state in the graph", () => {
  const scope = scopeFor("dc", ["dc"], "SebtPortal");
  it("keeps unprefixed names and values", () => {
    assert.equal(scope.sharesGraph, false);
    assert.equal(scope.resourceName("api"), "api");
    assert.equal(scope.portalDatabaseName, "SebtPortal");
    assert.equal(scope.portalHost, "localhost");
    assert.equal(scope.nextDistDir, undefined);
    assert.equal(scope.apiLogPath, undefined);
  });
  it("uses the database that the state runs alone with", () => {
    assert.equal(scopeFor("demo", ["demo"], "SebtPortalDemo").portalDatabaseName, "SebtPortalDemo");
  });
});

describe("scopeFor, several states in the graph", () => {
  for (const state of ["dc", "co", "zz"]) {
    it(`derives every value from '${state}'`, () => {
      const scope = scopeFor(state, ["dc", "co", "zz"], "SebtPortal");
      assert.equal(scope.sharesGraph, true);
      assert.equal(scope.resourceName("api"), `${state}-api`);
      assert.equal(scope.portalDatabaseName, `SebtPortal_${state}`);
      assert.equal(scope.portalHost, `${state}.localhost`);
      assert.equal(scope.nextDistDir, `.next-dev-${state}`);
      assert.equal(scope.apiLogPath, `logs/sebt-portal-${state}-.log`);
    });
  }
});
