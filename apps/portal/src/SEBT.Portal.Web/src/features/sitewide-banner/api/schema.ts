import { z } from 'zod'

/**
 * Sitewide banner state from GET /features/sitewide-banner.
 *
 * `message` holds per-language override copy keyed by ISO language code. An unknown
 * `type` (e.g. one added server-side before this bundle ships) degrades to 'info'
 * rather than failing the whole parse and hiding the banner; so do malformed
 * `dismissible` and `pages`, which fall back to not dismissible and every page.
 */
export const SitewideBannerResponseSchema = z.object({
  enabled: z.boolean(),
  message: z.record(z.string(), z.string()),
  type: z.enum(['info', 'success', 'warning', 'error']).catch('info').default('info'),
  dismissible: z.boolean().catch(false).default(false),
  pages: z.array(z.string()).catch([]).default([])
})

export type SitewideBannerResponse = z.infer<typeof SitewideBannerResponseSchema>
