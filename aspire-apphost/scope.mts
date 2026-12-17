// One state keeps unprefixed names; several states derive each name from the state code,
// so they cannot collide.

export interface StateScope {
  /** True when the graph holds more than one state. */
  readonly sharesGraph: boolean;
  readonly portalDatabaseName: string;
  readonly portalHost: string;
  readonly nextDistDir: string | undefined;
  readonly apiLogPath: string | undefined;
  resourceName(base: string): string;
}

export function scopeFor(
  state: string,
  statesInGraph: readonly string[],
  soloPortalDatabaseName: string,
): StateScope {
  const sharesGraph = statesInGraph.length > 1;
  return {
    sharesGraph,
    portalDatabaseName: sharesGraph ? `SebtPortal_${state}` : soloPortalDatabaseName,
    portalHost: sharesGraph ? `${state}.localhost` : "localhost",
    nextDistDir: sharesGraph ? `.next-dev-${state}` : undefined,
    apiLogPath: sharesGraph ? `logs/sebt-portal-${state}-.log` : undefined,
    resourceName: (base) => (sharesGraph ? `${state}-${base}` : base),
  };
}
