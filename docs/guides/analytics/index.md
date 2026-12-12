---
description: "How analytics works in the Summer EBT Portal and Enrollment Checker, how to configure it, and how to add events."
keywords: analytics data layer digitalData event tracking instrumentation page views CTA runtime configuration
---

# Analytics

The Summer EBT Portal and Enrollment Checker use the shared `@sebt/analytics` package to record page views, tagged clicks, performance metrics, and feature events such as a completed address update. This guide shows where those events come from, how to configure their destinations, and how to add and verify an event.

## At a glance

- **Data layer.** Both apps record analytics in `window.digitalData`, an in-memory record of page context, user context, and events.
- **Vendor bridges.** A bridge connects the data layer to each configured analytics destination. Feature code uses the same tracking API regardless of which destinations are enabled.

## How analytics works

1. The shared provider creates `window.digitalData` when the app starts in the browser. A full reload starts a new event log. [Analytics package](https://github.com/codeforamerica/sebt-self-service-portal/tree/main/packages/analytics/src)
2. The provider sets page context, including the app name and the current route’s `name`, `flow`, and `step`. The Portal restores user context as session and household data become available. [Page context](https://github.com/codeforamerica/sebt-self-service-portal/blob/b8a1d7a2e5eeaae88191cd10d686ff41109eb2f9/packages/analytics/src/DataLayerProvider.tsx#L84-L118) · [Household context](https://github.com/codeforamerica/sebt-self-service-portal/blob/b8a1d7a2e5eeaae88191cd10d686ff41109eb2f9/apps/portal/src/SEBT.Portal.Web/src/lib/analytics-helpers.ts#L35-L65)
3. An action or measurement triggers an event. The provider records `page_load` on the initial route and on pathname changes, `cta_click` for elements tagged with `data-analytics-cta`, and `web_vitals` as browser measurements become available. Feature code calls `trackEvent()` through `useDataLayer()` for outcomes such as `otp_result`.
4. The data layer assembles the payload from the context available at that moment. `trackEvent()` copies top-level scalar page fields and user fields marked with the `analytics` scope. If keys overlap, properties passed to `trackEvent()` take precedence, followed by user fields and then page fields. Automatic `page_load` events carry page context only. [Payload assembly](https://github.com/codeforamerica/sebt-self-service-portal/blob/b8a1d7a2e5eeaae88191cd10d686ff41109eb2f9/packages/analytics/src/data-layer.ts#L230-L294)
5. The data layer adds the event to `window.digitalData.event` and dispatches a browser event on `document`. The local log is available even when no destination is configured.
6. Each configured bridge listens for the browser event and forwards it through its vendor’s SDK. A bridge that starts late can replay the latest page view. [Page-view subscription](https://github.com/codeforamerica/sebt-self-service-portal/blob/b8a1d7a2e5eeaae88191cd10d686ff41109eb2f9/packages/analytics/src/data-layer.ts#L368-L410)

Some integrations collect activity independently. The Portal loads Google Analytics directly, the Enrollment Checker runs Meta and Adentifi pixels separately, and Mixpanel and Amplitude can collect additional activity through SDK autocapture. For a custom event emitted with `trackEvent()`, look for it in a destination connected through a data-layer bridge. [Portal layout](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/app/layout.tsx) · [Enrollment Checker analytics](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.EnrollmentChecker.Web/src/components/RuntimeAnalytics.tsx)

## Configure analytics

Each integration loads when its effective browser-facing key is set. Use the settings for the app and environment you’re working in.

| Integration | Portal server variable | Enrollment Checker `config.js` key | Enrollment Checker local fallback |
| --- | --- | --- | --- |
| Amplitude | `AMPLITUDE_API_KEY` | `amplitudeApiKey` | `NEXT_PUBLIC_AMPLITUDE_API_KEY` |
| Mixpanel | `MIXPANEL_TOKEN` | `mixpanelToken` | `NEXT_PUBLIC_MIXPANEL_TOKEN` |
| SiteImprove | `SITEIMPROVE_ID` | `siteImproveId` | `NEXT_PUBLIC_SITEIMPROVE_ID` |
| Google Analytics | `GA_ID` | | |

**Portal.** Set these variables in the Portal web app’s `.env.local` for local development. The deployed Next.js server reads them from its process environment at request time. In AWS development environments, OpenTofu passes the bridge settings into the web container. On IIS, use the environment variable entries in the deployed `web.config`. The Portal also uses the bridge settings to allow the corresponding vendor endpoints in its Content Security Policy (CSP). [Local settings](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/.env.example#L45) · [IIS template](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/scripts/ci/templates/web.config#L25) · [CSP configuration](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/proxy.ts)

**Enrollment Checker.** The checker is a static site. Its deploy workflow reads GitHub Actions environment variables and writes `config.js`, which sets `window.__CHECKER_CONFIG__`. The checker uses the matching `NEXT_PUBLIC_*` fallback when a key is absent from `config.js`. The deploy script omits blank values, so to disable an integration, make sure its key is absent from the deployed config and its build-time fallback is unset. [Deploy workflow](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/.github/workflows/deploy-enrollment-checker.yaml) · [Config writer](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/scripts/ci/write-checker-config.sh) · [Client config](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.EnrollmentChecker.Web/src/lib/client-config.ts)

## Add an event

### Track a link or button

Add `data-analytics-cta` to the element. Use a stable `snake_case` ID that can stay the same if the label changes. New IDs conventionally end in `_cta`. For phone, email, and third-party links, also add `data-analytics-cta-destination-type="external_only"`.

The shared click handler emits `cta_click` with the ID, the available page context, and a `cta_target` taken from the element’s `aria-label` or visible text. Tag elements whose labels are safe to send. [Address form example](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/features/address/components/AddressForm/AddressForm.tsx#L297)

### Track a page

Add the exact pathname to the app’s `analytics-routes.ts` with a `name`, `flow`, and `step`. The provider emits `page_load` automatically. For routes without an entry, it uses the document title and leaves `flow` and `step` empty. [Portal route map](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/lib/analytics-routes.ts) · [Enrollment Checker route map](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.EnrollmentChecker.Web/src/lib/analytics-routes.ts)

### Track an outcome in code

1. Add a `snake_case` event name to `packages/analytics/src/events.ts`. Document when it fires and which properties it carries. Add a matching row to the **Events** tab in the SEBT Data Layer Dictionary. For each new field, add a row to the **Page Data** or **User Data** tab, depending on its path.
2. In the client component, get `trackEvent` from `useDataLayer()`. Call it at the point where the outcome is known. The OTP verification form, for example, sets `otp_status` before emitting `AnalyticsEvents.OTP_RESULT` on the success and error paths.
3. Set the fields listed in the dictionary before calling `trackEvent()`. For `page.x`, call `setPageData('x', value)`. For `user.x`, call `setUserData('x', value, ['default', 'analytics'])` to include it in analytics. Use the second argument to `trackEvent()` only for fields with no data-layer path.
4. Test the event name and properties on the relevant paths. Use synthetic data and keep personally identifiable information out of analytics, including names, dates of birth, street addresses, and raw case or household IDs. [Event definitions](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/packages/analytics/src/events.ts) · [OTP verification example](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/features/auth/components/verify/VerifyOtpForm.tsx#L79)

For user context that should accompany later events, use `setUserData()` with the `analytics` scope, such as the Portal’s `ANALYTICS_SCOPE` helper. Set the field wherever the session or household data becomes available so it’s restored after a reload. Use the existing hashed identifier contract for household identifiers. [Portal analytics helpers](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/lib/analytics-helpers.ts) · [Hashed identifier contract](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/analytics/hashed-sebt-app-id.md)

## Verify and troubleshoot

Reproduce the action with test data and inspect `window.digitalData?.event` in the browser console. Check the event name and its `eventData` before checking a vendor dashboard.

| What you see | What to check |
| --- | --- |
| The event is missing from the local log | Check that the feature reached the `trackEvent()` call or that the clicked element has `data-analytics-cta`. |
| `flow` or `step` is empty or belongs to the previous page | Check the app’s route map. The provider updates route context on the next animation frame, so an event fired immediately on mount can pick up the previous page’s values. |
| A user field is missing | Check that the session or household data had loaded before the event fired and that the field has the `analytics` scope. |
| The event is in the local log but missing from the destination | Check the effective key and the vendor project it points to. Look in the browser’s Network and Console tabs for script or request failures, including Portal CSP blocks. If it’s a page view, check how the destination displays page views. A bridge can replay the latest page view when it attaches, so very early custom events and page views can behave differently. |

[Route timing example](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/hooks/useFlowStartAnalytics.ts) · [Page-view subscription](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/packages/analytics/src/data-layer.ts#L368)

## Where to go for generated API details

- [HouseholdAnalyticsIdentifiers](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Api.Models.Household.HouseholdAnalyticsIdentifiers.html) documents the backend record for analytics identifiers.
- [IIdentifierHasher](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Core.Services.IIdentifierHasher.html) documents the backend hashing interface, including `HashForAnalytics`.

## Related documentation

- [ADR 0025 - Vendor-agnostic data layer](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/adr/0025-vendor-agnostic-data-layer.md) explains the design and the role of vendor bridges.
- [ADR 0023 - Runtime client configuration](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/adr/0023-runtime-client-config.md) explains why the Portal serves browser configuration at request time.
- [ADR 0029 - Co-loaded error code taxonomy](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/adr/0029-co-loaded-error-code-taxonomy.md) defines the shared `error_code` values.
