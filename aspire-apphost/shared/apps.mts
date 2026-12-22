// The .NET API and the Next.js front ends.
//
// This module makes the API with the configuration that each state uses. Then each state
// module attaches its own environment and its own waits to that resource. Thus the
// wiring of a state stays near the resources that need it.

import { resolve } from "node:path";

import { EndpointProperty, refExpr } from "../.aspire/modules/aspire.mjs";
import type {
  DistributedApplicationBuilder,
  ExecutableResource,
  NextJsAppResource,
  ProjectResource,
} from "../.aspire/modules/aspire.mjs";
import { repoRoot } from "../config.mjs";
import type { AppHostConfig } from "../config.mjs";
import type { PortalDatabase } from "./database.mjs";

export async function addApi(
  builder: DistributedApplicationBuilder,
  config: AppHostConfig,
  shared: PortalDatabase,
  options: { jwtSecretSupplied: boolean },
): Promise<ProjectResource> {
  // The `http` launch profile gives ASPNETCORE_ENVIRONMENT and
  // Seeding__EnableDevEndpoints. Thus this module does not set them again.
  const api = await builder
    .addProject(
      config.scope.resourceName("api"),
      resolve(
        repoRoot,
        "apps/portal/src/SEBT.Portal.Api/SEBT.Portal.Api.csproj",
      ),
      { launchProfileOrOptions: "http" },
    )
    .withEnvironment("STATE", config.state)
    .withEnvironment("ConnectionStrings__DefaultConnection", shared.portalDb)
    // PluginAssemblyPaths is not here. The connector build capability stages the DLLs,
    // and it gives the path. Read ../capabilities/connector-build/contract.mts.
    //
    // The OTLP exporter is not here either. The telemetry capability owns it, and it
    // runs after the web applications exist, because all 3 of them export. Read
    // ../capabilities/telemetry/contract.mts.
    .waitFor(shared.portalDb);

  // Doppler supplies the signing key when it is in use, and the API must get one value only.
  if (!options.jwtSecretSupplied) {
    // JwtSettings.SecretKey is empty in appsettings.json. The key is [Required], and it has
    // a minimum of 32 characters. Thus the API fails its options validation at start,
    // unless the gitignored appsettings.Development.json gives a value.
    //
    // Without Doppler, Aspire makes this value, and this module does not write one. Thus no
    // repository holds a signing key. A token from before a restart is not valid after the
    // restart. This is not a problem on a local machine, because a token expires in 15 minutes.
    const jwtSecret = await builder.addParameterWithGeneratedValue(
      config.scope.resourceName("jwt-secret"),
      { minLength: 64, lower: true, upper: true, numeric: true },
      { secret: true },
    );
    await api.withEnvironment("JwtSettings__SecretKey", jwtSecret);
  }

  const { sharesGraph, apiLogPath } = config.scope;
  if (sharesGraph && apiLogPath !== undefined) {
    // The `http` launch profile pins port 5280, and only one API can hold it.
    await api.withEndpointCallback("http", async (endpoint) => {
      await endpoint.port.set(null);
    });
    // Without a health check, `waitFor` on this API returns as soon as its process exists.
    await api.withHttpHealthCheck({ path: "/health", statusCode: 200, endpointName: "http" });
    // MSBuild reads this from the environment; otherwise each start rebuilds the portal
    // in its dev server's folder.
    await api.withEnvironment("BuildFrontend", "false");
    // Both APIs share one content root, so each needs its own log file. WriteTo[0] is the
    // File sink in the API's appsettings.json.
    await api.withEnvironment("Serilog__WriteTo__0__Args__path", apiLogPath);
  }

  return api;
}

export async function addWorkspaceInstall(
  builder: DistributedApplicationBuilder,
): Promise<ExecutableResource> {
  // Both apps are members of one pnpm workspace, so one install at the root serves both.
  // An install for each app would run two installs into one node_modules at the same time.
  const workspaceInstall = await builder
    .addExecutable("workspace-install", "pnpm", repoRoot, ["install"])
    // A finished one-shot job otherwise stays in the dashboard and looks like a fault.
    .withHiddenOnCompletion();

  return workspaceInstall;
}

export async function addPortal(
  builder: DistributedApplicationBuilder,
  config: AppHostConfig,
  api: ProjectResource,
  workspaceInstall: ExecutableResource,
  options: { portalPort: number | undefined },
): Promise<NextJsAppResource> {
  const apiEndpoint = await api.getEndpoint("http");

  // `withPnpm` runs `pnpm dev`. Thus the `predev` hook of the package continues to make
  // the design tokens and the locale files. This is the same loop as `pnpm web:dev`.
  //
  // STATE has no prefix, and this is intentional. Next puts each NEXT_PUBLIC_* reference
  // into the build. Thus the portal keeps the state on the server, and it writes the
  // state onto `<html data-state>` for each request. Read
  // docs/adr/0023-runtime-client-config.md.
  //
  // The OTLP exporter and the browser logs are not here. Read
  // ../capabilities/telemetry/contract.mts.
  const web = await builder
    .addNextJsApp(
      config.scope.resourceName("web"),
      resolve(repoRoot, "apps/portal/src/SEBT.Portal.Web"),
    )
    .withPnpm({ install: false })
    .withEnvironment("STATE", config.state)
    .withEnvironment("BACKEND_URL", apiEndpoint)
    .waitForCompletion(workspaceInstall)
    .waitFor(api);

  // This updates the `http` endpoint that addNextJsApp made, and does not add a second one.
  if (options.portalPort !== undefined) {
    await web.withHttpEndpoint({ port: options.portalPort });
  }

  if (config.scope.nextDistDir) {
    // One dev server per state runs from this folder, so each writes to its own build folder.
    await web.withEnvironment("NEXT_DIST_DIR", config.scope.nextDistDir);
    // The theme file exists only after the portal's `predev` generators finish.
    await web.withHttpHealthCheck({
      path: `/themes/theme-${config.state}.css`,
      statusCode: 200,
      endpointName: "http",
    });
  }

  if (config.scope.sharesGraph) {
    // Cookies ignore ports, so each state's portal gets its own hostname on the dashboard.
    await web.withUrlForEndpoint("http", async (url) => {
      url.url = (url.url ?? "").replace("localhost", config.scope.portalHost);
    });
  }

  return web;
}

export async function addChecker(
  builder: DistributedApplicationBuilder,
  config: AppHostConfig,
  api: ProjectResource,
  web: NextJsAppResource,
  workspaceInstall: ExecutableResource,
): Promise<NextJsAppResource> {
  const apiEndpoint = await api.getEndpoint("http");

  // deploy-enrollment-checker.yaml builds and sends a static export for DC and for CO.
  // Thus the checker belongs to the graph of each state, and not to the CO graph alone.
  //
  // In a deployed environment, the checker reads window.__CHECKER_CONFIG__ from a
  // config.js. The deploy writes that file into the bucket of the checker, and that file
  // goes with a static export only. Here the checker is not a static export, so
  // lib/client-config.ts uses the build-time environment below.
  //
  // The other flags keep the defaults of their schema. These flags are the school field,
  // the bot protection, and the analytics keys. A developer who needs one of them can set
  // it in the .env.local of the application. Next still reads that file, because the
  // values below have the higher priority.
  //
  // NEXT_PUBLIC_API_BASE_URL is absent, and this is intentional. Without it, the browser
  // calls the /api/enrollment/* route handlers of the checker, and those handlers send
  // the request to BACKEND_URL. The static export does not include those routes. There
  // the deployed apiBaseUrl points to the portal.
  //
  // STATE and NEXT_PUBLIC_STATE go together. The next.config.ts of the checker gets
  // NEXT_PUBLIC_STATE from STATE, and it writes over the value that it received. STATE
  // alone controls the build. NEXT_PUBLIC_STATE alone would be discarded, and the build
  // would quietly give the checker of CO.
  const { sharesGraph, nextDistDir, portalHost } = config.scope;
  const checker = await builder
    .addNextJsApp(
      config.scope.resourceName("enrollment-checker"),
      resolve(repoRoot, "apps/portal/src/SEBT.EnrollmentChecker.Web"),
      // Every state's generators write the same files, so each checker is built
      // before the next state's run.
      sharesGraph ? { runScriptName: "start:built" } : undefined,
    )
    .withPnpm({ install: false })
    .withEnvironment("STATE", config.state)
    .withEnvironment("NEXT_PUBLIC_STATE", config.state)
    .withEnvironment("BACKEND_URL", apiEndpoint)
    .waitForCompletion(workspaceInstall)
    .waitFor(api);

  if (sharesGraph && nextDistDir !== undefined) {
    // Aspire sets `development`, and `next build` then fails prerendering `/_global-error`.
    await checker.withEnvironment("NODE_ENV", "production");
    await checker.withEnvironment("NEXT_DIST_DIR", nextDistDir);
    // Without a health check, `waitFor` on this checker returns before its build finishes.
    await checker.withHttpHealthCheck({ path: "/", statusCode: 200, endpointName: "http" });
    // The portal's generators also write shared design-system files, so the checker's
    // generators run after them.
    await checker.waitFor(web);
  }

  // The portal returns CORS headers for the origin of the checker, and the checker has a
  // link back to the portal. Thus each application needs the URL of the other. An
  // endpoint reference resolves after Aspire allocates the port. Thus a reference in both
  // directions is correct.
  await web.withEnvironment(
    "ENROLLMENT_CHECKER_ORIGIN",
    await checker.getEndpoint("http"),
  );
  const portalEndpoint = await web.getEndpoint("http");
  // The link back lands on the state's portal hostname, where that portal's cookies live.
  await checker.withEnvironment(
    "NEXT_PUBLIC_PORTAL_URL",
    sharesGraph
      ? refExpr`http://${portalHost}:${await portalEndpoint.property(EndpointProperty.Port)}`
      : portalEndpoint,
  );

  return checker;
}
