/**
 * Analytics event name constants from the SEBT Data Layer Dictionary.
 * All events use Analytics scope.
 */

// Global
/** Fired by the provider on the initial route and on each pathname change. Carries page context only. */
export const PAGE_LOAD = 'page_load'
/**
 * Fired when the user clicks any element tagged with `data-analytics-cta` (via the global
 * CtaTracker delegated listener). Carries:
 *  - `cta_id` (event): stable, snake_case identifier for the clicked CTA, read from the
 *    element's `data-analytics-cta` attribute (falls back to the element id). Kept stable
 *    across copy/markup changes; convention is a trailing `_cta`. Address-update help/support
 *    examples: `address_form_contact_us_cta`, `address_not_found_contact_us_cta`.
 *  - `cta_target` (event): human-readable label — the element's `aria-label`, else its
 *    trimmed text content.
 *  - `cta_destination_type` (event, optional): from `data-analytics-cta-destination-type`,
 *    e.g. `external_only` for phone/mailto/third-party links; omitted for internal navigation.
 *  - `flow` + `step` (page): auto-merged from page context (see lib/analytics-routes.ts); on
 *    the address-update flow these are `flow: 'address_update'` with the route's step.
 */
export const CTA_CLICK = 'cta_click'
/**
 * Fired once per Web Vitals metric (ttfb, fcp, lcp, cls, inp) as it finalizes — at most
 * five per hard page load. Carries `metric_name`, `metric_value` (ms for timing metrics,
 * unitless 4-decimal for CLS), `metric_rating`, plus `page_instance_id` and `initial_path`,
 * which pin late-finalizing metrics (CLS/INP report at page-hide) to the page load they
 * measured even if the user has since soft-navigated.
 * CLS and INP are cumulative and can grow after they first finalize; the recorded value is the
 * metric as of the first page-hide — an accepted tradeoff for strict once-per-load semantics.
 */
export const WEB_VITALS = 'web_vitals'

// Authentication
/** Fired when the user submits their email for a one-time code, and again on each resend. */
export const OTP_REQUEST = 'otp_request'
/** Fired when the user submits a one-time code that passes format validation, before the API call. */
export const OTP_CHALLENGE = 'otp_challenge'
/**
 * Fired when code verification settles. Carries `otp_status` (page); `authenticated` (user)
 * is set once the code is accepted.
 */
export const OTP_RESULT = 'otp_result'
/** Fired when the user chooses to sign in through the identity provider, before the redirect. */
export const OIDC_START = 'oidc_start'

// ID Proofing
/** Fired when the user submits the ID proofing form with valid fields, before the API call. */
export const IDV_PRIMARY_START = 'idv_primary_start'
/**
 * Fired when the ID proofing API call returns. Carries `idv_primary_status` (page), plus
 * `idv_primary_reason` (page) on failure and `docv_required` (user) when documents are needed.
 */
export const IDV_PRIMARY_RESULT = 'idv_primary_result'
/** Fired when the user starts document capture. */
export const DOCV_START = 'docv_start'
/** Defined for a document upload step. No code fires it. */
export const DOCV_UPLOAD = 'docv_upload'
/** Fired when document verification ends as verified or rejected. Carries `docv_status` (page). */
export const DOCV_RESULT = 'docv_result'
/** Fired when the user retries document capture after being asked to resubmit. */
export const DOCV_RESUBMIT = 'docv_resubmit'
/** Fired with `docv_result` when document verification ends. Carries `idv_final_status` (page). */
export const IDV_FINAL_RESULT = 'idv_final_result'

// Benefits Dashboard
/**
 * Fired when the dashboard's household request settles. Carries `household_status`, `household_type`,
 * `error_code` and `household_reason` (page), each set only on the outcomes it applies to.
 */
export const HOUSEHOLD_RESULT = 'household_result'

// Self-Service Address Update & Replacement Card

/** Fired when the user enters the address update form. */
export const ADDRESS_UPDATE_START = 'address_update_start'
/**
 * Fired when the address update API call completes. Carries `address_update_status` and
 * `address_state_category` (page) — the latter classifies the submitted state as `home_state`
 * or `out_of_state` relative to the deployment's home state.
 */
export const ADDRESS_UPDATE_SUBMIT = 'address_update_submit'
/** Fired when the address update API call fails. Carries `error_code` (page). */
export const ADDRESS_UPDATE_ERROR = 'address_update_error'
/**
 * Fired when local (client-side) form validation blocks the address-update submit before any
 * backend request — so failures like an over-length street address are still measured. Carries
 * `error_code` and `field_name` (page); `flow`/`step` ride along from the page context.
 */
export const ADDRESS_UPDATE_VALIDATION_ERROR = 'address_update_validation_error'
/** Fired when the user enters the card replacement flow. */
export const CARD_REPLACEMENT_START = 'card_replacement_start'
/** Fired when the card replacement API call completes. Carries `card_replacement_status` (page). */
export const CARD_REPLACEMENT_SUBMIT = 'card_replacement_submit'
/** Fired when the card replacement API call fails. Carries `error_code` (page). */
export const CARD_REPLACEMENT_ERROR = 'card_replacement_error'

// Enrollment Checker — per the SEBT Data Layer Dictionary, each event carries
// the analytics-scoped page + user context the data layer has at fire time
// (merged automatically by `_trackEvent`). Privacy: none of these payloads
// include child PII (firstName, lastName, DOB, school) — verified by tests.

/** Fired when the user lands on the child-form page. Carries `name` + `application` from page context. */
export const ENROLLMENT_CHECK_START = 'enrollment_check_start'
/** Fired when the eligibility result page loads. Carries `enrollment_match_type` (page) + `sebt_eligible` (user). */
export const ENROLLMENT_CHECK_RESULT = 'enrollment_check_result'
/** Fired when the submission API call fails. Carries `error_code` (page). */
export const ENROLLMENT_CHECK_ERROR = 'enrollment_check_error'
