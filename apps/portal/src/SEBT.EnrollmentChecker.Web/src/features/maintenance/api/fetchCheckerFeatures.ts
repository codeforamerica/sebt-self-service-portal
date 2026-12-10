import { z } from 'zod'

export const checkerFeaturesSchema = z.object({
  // Optional for deploy-order safety: the statically-hosted checker and the API deploy
  // independently, and a strict field here would fail the whole features parse against
  // an API that doesn't send it yet. Missing means the checker has no banner to show.
  sitewideBanner: z
    .object({
      enabled: z.boolean(),
      // Per-language override copy keyed by ISO language code, e.g. { en: '...', es: '...' }.
      // The copy is runtime configuration so it can change without a deployment.
      message: z.record(z.string(), z.string()),
      // An unknown future type degrades to 'info' rather than failing the whole parse.
      type: z.enum(['info', 'success', 'warning', 'error']).catch('info').default('info'),
      // Malformed values degrade to not dismissible and every page, never a failed parse.
      dismissible: z.boolean().catch(false).default(false),
      pages: z.array(z.string()).catch([]).default([])
    })
    .optional(),
  // Legacy shape of the banner, still sent for older bundles. Optional for the same
  // deploy-order reason, so the API can drop it once no deployed bundle reads it.
  maintenanceBanner: z
    .object({
      enabled: z.boolean(),
      message: z.record(z.string(), z.string())
    })
    .optional(),
  // Optional for deploy-order safety: the statically-hosted checker and the API deploy
  // independently, and a strict field here would fail the whole features parse (hiding
  // the sitewide banner too) against an API that doesn't send it yet. Missing means
  // the outage page is off.
  outagePage: z
    .object({
      enabled: z.boolean()
    })
    .optional(),
  // Absent when the income-screening flag is off, and optional for the same
  // deploy-order reason as outagePage. Either way the checker withdraws the
  // screening tool rather than screening against figures it doesn't have.
  incomeEligibility: z
    .object({
      baseThreshold: z.number(),
      perMemberIncrement: z.number(),
      maxHouseholdSize: z.number().int().positive()
    })
    .nullish(),
  // Optional for the same deploy-order reason as outagePage. Missing reads as
  // closed, so an API that doesn't send it yet can't surface a dead apply link.
  apply: z
    .object({
      enabled: z.boolean()
    })
    .optional(),
  // Optional for the same deploy-order reason, but missing reads the other way —
  // as an open season. An API that predates the field must not put the checker
  // into past-tense copy telling families enrollment has ended.
  enrollment: z
    .object({
      enabled: z.boolean()
    })
    .optional()
})

export type CheckerFeatures = z.infer<typeof checkerFeaturesSchema>

// Mirrors the SSR proxy route's upstream bound. Without a timeout a hung connection
// parks the query in 'fetching' forever: no data, no error, and no further polls,
// because React Query won't start an interval refetch while one is still in flight.
const TIMEOUT_MS = 10_000

/**
 * Fetches runtime feature state for the checker (sitewide banner toggle + copy, outage page, apply and enrollment state).
 *
 * @param apiBaseUrl - SSG: portal Node server URL (NEXT_PUBLIC_API_BASE_URL).
 *                     SSR: '' (same-origin /api route handles it).
 * @param signal - React Query's abort signal, so superseded or unmounted fetches cancel.
 */
export async function fetchCheckerFeatures(apiBaseUrl: string, signal?: AbortSignal): Promise<CheckerFeatures> {
  const url = `${apiBaseUrl}/api/enrollment/features`
  const timeoutSignal = AbortSignal.timeout(TIMEOUT_MS)
  const response = await fetch(url, {
    signal: signal ? AbortSignal.any([signal, timeoutSignal]) : timeoutSignal
  })
  if (!response.ok) {
    // The URL distinguishes "proxy broken" (same-origin) from "API broken" (absolute)
    // in a user's console capture.
    throw new Error(`Checker features request to ${url} failed with status ${response.status}`)
  }
  return checkerFeaturesSchema.parse(await response.json())
}
