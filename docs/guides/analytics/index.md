---
description: "How analytics works in the Summer EBT Portal and Enrollment Checker, how to configure it, and how to add events."
keywords: analytics data layer digitalData event tracking instrumentation page views CTA runtime configuration
---

# Analytics

The Summer EBT Portal and Enrollment Checker use the shared `@sebt/analytics` package to record page views, tagged clicks, performance metrics, and feature events such as a completed address update. This guide shows where those events come from, how to configure their destinations, and how to add and verify an event.

## At a glance

- **Stack.** Both apps use TypeScript, React 19 and Next.js 16. Their shared `@sebt/analytics` package lives in `packages/analytics` and runs in the browser.
- **Data layer.** Both apps use `window.digitalData` as a vendor-neutral, in-memory record of page context, user context and events.
- **Vendor bridges.** Each state can enable the Amplitude, Mixpanel and SiteImprove bridges independently by setting the Amplitude API key, Mixpanel token or SiteImprove ID. Feature code uses the same tracking API regardless of which bridges are enabled.
- **Privacy.** The `analytics` scope controls which fields `trackEvent()` includes from user context. Amplitude and Mixpanel autocapture bypass the data layer and its scope check. See “Autocapture and privacy” for details.

## How analytics works

1. The shared provider creates `window.digitalData` when the app starts in the browser. A full reload starts a new event log. [Analytics package](https://github.com/codeforamerica/sebt-self-service-portal/tree/main/packages/analytics/src)
2. The provider sets page context, including the app name and the current route’s `name`, `flow`, and `step`. The Portal restores user context as session and household data become available. [Page context](https://github.com/codeforamerica/sebt-self-service-portal/blob/b8a1d7a2e5eeaae88191cd10d686ff41109eb2f9/packages/analytics/src/DataLayerProvider.tsx#L84-L118) · [Household context](https://github.com/codeforamerica/sebt-self-service-portal/blob/b8a1d7a2e5eeaae88191cd10d686ff41109eb2f9/apps/portal/src/SEBT.Portal.Web/src/lib/analytics-helpers.ts#L35-L65)
3. An action or measurement triggers an event. The provider records `page_load` on the initial route and on pathname changes, `cta_click` for elements tagged with `data-analytics-cta`, and `web_vitals` as browser measurements become available. Feature code calls `trackEvent()` through `useDataLayer()` for outcomes such as `otp_result`.
4. The data layer assembles the payload from the context available at that moment. `trackEvent()` copies top-level scalar page fields and user fields marked with the `analytics` scope. If keys overlap, properties passed to `trackEvent()` take precedence, followed by user fields and then page fields. Automatic `page_load` events carry page context only. [Payload assembly](https://github.com/codeforamerica/sebt-self-service-portal/blob/b8a1d7a2e5eeaae88191cd10d686ff41109eb2f9/packages/analytics/src/data-layer.ts#L230-L294)
5. The data layer adds the event to `window.digitalData.event` and dispatches a browser event on `document`. The local log is available even when no destination is configured.
6. Each configured bridge listens for the browser event and forwards it through its vendor’s SDK. A bridge that starts late can replay the latest page view. [Page-view subscription](https://github.com/codeforamerica/sebt-self-service-portal/blob/b8a1d7a2e5eeaae88191cd10d686ff41109eb2f9/packages/analytics/src/data-layer.ts#L368-L410)

The Portal loads Google Analytics directly. The Enrollment Checker runs Meta and Adentifi pixels separately. For a custom event emitted with `trackEvent()`, look for it in a destination connected through a data-layer bridge. [Portal layout](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/app/layout.tsx) · [Enrollment Checker analytics](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.EnrollmentChecker.Web/src/components/RuntimeAnalytics.tsx)

## Autocapture and privacy

When you set an Amplitude key or a Mixpanel token, the corresponding bridge enables SDK autocapture. Neither app has a separate setting to turn it off. **Autocaptured events bypass the data layer.** The SDK collects activity directly from the page and sends it to the vendor, so the `analytics` scope check on user fields doesn’t apply.

Both SDKs attach the full page URL, including the query string, to events. Both also send their own page views. With the current defaults, expect two page views per navigation in each configured vendor’s dashboard, one from the bridge and one from the SDK.

### What the SDKs collect

- **Amplitude** tracks page views, sessions, form starts and submissions, file downloads, rage clicks, dead clicks, network requests that return HTTP status codes 500 through 599, and web vitals. It tracks clicks and changes on elements such as links, buttons, form controls, labels, video and audio players. It also tracks clicks on `div`, `span` and heading elements (`h1` through `h6`) when it detects a DOM change or navigation within 500 milliseconds of the click. Click events include up to 255 characters of the element’s visible text. Automatic pattern masking covers only likely credit card numbers, Social Security numbers and email addresses.
- **Mixpanel** tracks page views, clicks, dead clicks, rage clicks, input changes, scrolling and form submissions. It collects element attributes such as `aria-label`, `href`, `name`, `role`, `title`, `type`, `id` and `class`. It omits visible text by default.

Neither SDK’s default form tracking reads the text a person types into a field. If the app displays that information in an element a person clicks, Amplitude may collect it as visible text. Both vendors can receive it in a URL. When reviewing a flow for privacy, check URLs, visible text and element attributes as well as the data layer.

### Privacy defaults

- **Amplitude** has IP address collection turned off. It stores its identifier in a first-party cookie with a 365-day expiration. The bridge passes `session` for `identityStorage`, but the SDK expects `sessionStorage` and falls back to a cookie.
- **Mixpanel** has session replay turned off. It uses the request IP address to derive location.

Amplitude project settings can override autocapture defaults. The apps load the latest Mixpanel SDK from a CDN, so its defaults can change. To verify what a deployment sends, use synthetic data and inspect the vendor requests in the browser’s Network tab. The local event log shows only data-layer events.

[Amplitude bridge](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/packages/analytics/src/amplitude-bridge.ts) · [Mixpanel bridge](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/packages/analytics/src/mixpanel-bridge.ts)

## Configure analytics

Each state chooses which analytics integrations to enable by setting the corresponding vendor keys, tokens or IDs. The Portal and Enrollment Checker read their settings differently.

The shared analytics code, including event definitions and vendor bridges, lives in the portal repository. Use the example files in your state's assets repository as a reference. The template's build workflow doesn't load them automatically. Set vendor keys in the Portal server's environment and in the Enrollment Checker's `config.js` or build-time environment.

### Analytics settings

The [state assets template](https://github.com/codeforamerica/sebt-self-service-portal-state-assets-template) includes two example files that list the available settings.

- [`config/portal.env.example`](https://github.com/codeforamerica/sebt-self-service-portal-state-assets-template/blob/main/config/portal.env.example) lists the Portal server variables.
- [`config/checker.env.example`](https://github.com/codeforamerica/sebt-self-service-portal-state-assets-template/blob/main/config/checker.env.example) lists the Enrollment Checker's build-time variables and their corresponding `config.js` keys.

| Integration | Portal server variable | Enrollment Checker `config.js` key | Enrollment Checker build-time fallback |
| --- | --- | --- | --- |
| Amplitude | `AMPLITUDE_API_KEY` | `amplitudeApiKey` | `NEXT_PUBLIC_AMPLITUDE_API_KEY` |
| Mixpanel | `MIXPANEL_TOKEN` | `mixpanelToken` | `NEXT_PUBLIC_MIXPANEL_TOKEN` |
| SiteImprove | `SITEIMPROVE_ID` | `siteImproveId` | `NEXT_PUBLIC_SITEIMPROVE_ID` |
| Google Analytics | `GA_ID` | | |
| Meta pixel | | `metaPixel` | `NEXT_PUBLIC_META_PIXEL` |
| Meta pixel event name | | `metaPixelAction` | `NEXT_PUBLIC_META_PIXEL_ACTION` |
| Adentifi pixel, landing page | | `adentifiPixelLanding` | `NEXT_PUBLIC_ADENTIFI_PIXEL_LANDING` |
| Adentifi pixel, disclaimer page | | `adentifiPixelApplyNow` | `NEXT_PUBLIC_ADENTIFI_PIXEL_APPLY_NOW` |

Set `metaPixel` to load the Meta pixel in the Enrollment Checker. The optional `metaPixelAction` setting names the custom event the checker sends when someone submits a check. The checker sends this event only when both settings are present and Meta’s `fbq` function is available.

These values are visible to the browser. Use only keys that vendors intend for client-side use.

### Portal

For local development, set the server variables in the Portal web app's `.env.local`.

For deployed environments, configure your host to pass the variables to the Next.js server. The server reads them from its process environment at request time. On IIS, for example, set them in the deployed `web.config` file.

The Portal also uses the Amplitude, Mixpanel, and SiteImprove settings to allow the corresponding vendor endpoints in its Content Security Policy (CSP).

[Local settings](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/.env.example#L45) · [IIS template](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/scripts/ci/templates/web.config#L25) · [CSP configuration](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/proxy.ts)

### Enrollment Checker

The Enrollment Checker is a static site. Configure your state's build or deployment workflow to write a `config.js` file alongside the static files. This file sets `window.__CHECKER_CONFIG__`.

The checker looks for each setting in `config.js` first. If a key is absent, it uses the corresponding `NEXT_PUBLIC_*` value supplied at build time.

The portal repository includes a [script that writes `config.js` from environment variables](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/scripts/ci/write-checker-config.sh). You can use it in your own workflow. The script omits blank values.

To disable an integration, remove its key from `config.js` and make sure its build-time fallback is unset.

[Client configuration](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.EnrollmentChecker.Web/src/lib/client-config.ts)

### Household identifiers

States can enable hashed household identifiers through the `enable_household_analytics_identifiers` feature flag in the Portal API's configuration. The flag is off by default. Colorado currently enables it.

[State configuration example](https://github.com/codeforamerica/sebt-self-service-portal-state-assets-template/blob/main/config/appsettings.example.json) · [Hashed household identifiers](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/analytics/hashed-sebt-app-id.md)

### Code for America's development environments

Set the following GitHub Actions variables separately for each GitHub environment (`dev-co` and `dev-dc`). The first three variables have no `ENROLLMENT_CHECKER_` prefix because both apps use them. [OpenTofu](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/.github/workflows/deploy-config.yaml#L50-L54) passes those values to the Portal web container in AWS.

For the Enrollment Checker, the [deployment workflow](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/.github/workflows/deploy-enrollment-checker.yaml) runs `write-checker-config.sh` to generate `config.js`. If a variable is unset, the script omits its key and the checker uses the build-time fallback, if present.

| GitHub Actions environment variable | `config.js` key |
| --- | --- |
| `AMPLITUDE_API_KEY` | `amplitudeApiKey` |
| `MIXPANEL_TOKEN` | `mixpanelToken` |
| `SITEIMPROVE_ID` | `siteImproveId` |
| `ENROLLMENT_CHECKER_META_PIXEL` | `metaPixel` |
| `ENROLLMENT_CHECKER_META_PIXEL_ACTION` | `metaPixelAction` |
| `ENROLLMENT_CHECKER_ADENTIFI_PIXEL_LANDING` | `adentifiPixelLanding` |
| `ENROLLMENT_CHECKER_ADENTIFI_PIXEL_APPLY_NOW` | `adentifiPixelApplyNow` |

## Add an event

### Track a link or button

Add `data-analytics-cta` to the element. Use a stable `snake_case` ID that can stay the same if the label changes. New IDs conventionally end in `_cta`. For phone, email, and third-party links, also add `data-analytics-cta-destination-type="external_only"`.

The shared click handler emits `cta_click` with the ID, the available page context, and a `cta_target` taken from the element’s `aria-label` or visible text. Tag only elements whose labels are safe to send. The tag controls only `cta_click`. Amplitude can capture the visible text of any element it tracks, even if the element has no `data-analytics-cta` tag. [Address form example](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/features/address/components/AddressForm/AddressForm.tsx#L297)

### Track a page

Add the exact pathname to the app’s `analytics-routes.ts` with a `name`, `flow`, and `step`. The provider emits `page_load` automatically. For routes without an entry, it uses the document title and leaves `flow` and `step` empty. [Portal route map](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/lib/analytics-routes.ts) · [Enrollment Checker route map](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.EnrollmentChecker.Web/src/lib/analytics-routes.ts)

### Track an outcome in code

Look up event names in `packages/analytics/src/events.ts`. The comment above each constant describes the event and any fields it sets.

1. Add a constant for the new `snake_case` event name in `events.ts`. In a comment above the constant, document when the event fires and which properties it carries.
2. In the client component, get `trackEvent` from `useDataLayer()`. Call it at the point where the outcome is known. The OTP verification form, for example, sets `otp_status` before emitting `AnalyticsEvents.OTP_RESULT` on the success and error paths.
3. Set the fields documented in the comment above the event’s constant in `events.ts` before calling `trackEvent()`. For `page.x`, call `setPageData('x', value)`. For `user.x`, call `setUserData('x', value, ['default', 'analytics'])` to include it in analytics. Use the second argument to `trackEvent()` only for fields with no data-layer path.

   The OTP verification form calls `useDataLayer()` in the component and runs the last three calls in its submit handler. This excerpt shows the success path and omits the session refresh and error handling.

   ```ts
   import { AnalyticsEvents, useDataLayer } from '@sebt/analytics'

   const { setPageData, setUserData, trackEvent } = useDataLayer()

   setPageData('otp_status', 'success')
   setUserData('authenticated', true, ['default', 'analytics'])
   trackEvent(AnalyticsEvents.OTP_RESULT)
   ```

   [OTP verification example](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/features/auth/components/verify/VerifyOtpForm.tsx#L83-L101)

4. Test the event name and properties on the relevant paths. Use synthetic data and keep personally identifiable information out of analytics, including names, dates of birth, street addresses, and raw case or household IDs. [Event definitions](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/packages/analytics/src/events.ts)

For user context that should accompany later events, use `setUserData()` with the `analytics` scope, such as the Portal’s `ANALYTICS_SCOPE` helper. Set the field wherever the session or household data becomes available so it’s restored after a reload. Use the existing hashed identifier contract for household identifiers. [Portal analytics helpers](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/lib/analytics-helpers.ts) · [Hashed identifier contract](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/analytics/hashed-sebt-app-id.md)

Code for America maintains the [**SEBT Data Layer Dictionary**](https://docs.google.com/spreadsheets/d/1xeL6JP8vnyH0AjeKoB2w7zM63iWC-JSNB8CQ8uYi3mg/edit?gid=736231375#gid=736231375) in a Google Sheet outside this repository. If you can’t open the sheet, select **Request access** in Google Sheets. If you have edit access, add one row per new event to the **Events** tab. For each new page or user field, add a row to **Page Data** or **User Data**, respectively.

## Verify and troubleshoot

Reproduce the action with test data and inspect `window.digitalData?.event` in the browser console. Check the event name and its `eventData` before checking a vendor dashboard.

| What you see | What to check |
| --- | --- |
| The event is missing from the local log | Check that the feature reached the `trackEvent()` call or that the clicked element has `data-analytics-cta`. |
| `flow` or `step` is empty or belongs to the previous page | Check the app’s route map. `PageTracker` updates route context on the next animation frame, so an event fired on mount can pick up the previous page’s values. Use `requestAnimationFrame` to defer `trackEvent()` to that frame. Follow the pattern in the Portal’s `useFlowStartAnalytics` hook. |
| A user field is missing | Check that the session or household data had loaded before the event fired and that the field has the `analytics` scope. |
| The event is in the local log but missing from the destination | Check which key the browser uses and which vendor project it points to. Look in the browser’s Network and Console tabs for script or request failures, including Portal CSP blocks. A bridge can replay the latest page view when it attaches, so very early custom events and page views can behave differently. |
| One navigation appears twice in Amplitude or Mixpanel | The bridge forwards the data layer’s page view and the SDK sends a second one through autocapture. In Mixpanel, both events are named `$mp_web_page_view`. |

[How `useFlowStartAnalytics` defers a flow-start event by one frame](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/apps/portal/src/SEBT.Portal.Web/src/hooks/useFlowStartAnalytics.ts) · [Page-view subscription](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/packages/analytics/src/data-layer.ts#L370)

## Where to go for generated API details

- [HouseholdAnalyticsIdentifiers](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Api.Models.Household.HouseholdAnalyticsIdentifiers.html) documents the backend record for analytics identifiers.
- [IIdentifierHasher](https://codeforamerica.github.io/sebt-self-service-portal/api/SEBT.Portal.Core.Services.IIdentifierHasher.html) documents the backend hashing interface, including `HashForAnalytics`.

## Related documentation

- [Vendor-agnostic data layer](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/adr/0025-vendor-agnostic-data-layer.md) explains the design and the role of vendor bridges.
- [Runtime client configuration](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/adr/0023-runtime-client-config.md) explains why the Portal serves browser configuration at request time.
- [Co-loaded error code taxonomy](https://github.com/codeforamerica/sebt-self-service-portal/blob/main/docs/adr/0029-co-loaded-error-code-taxonomy.md) defines the shared `error_code` values.
