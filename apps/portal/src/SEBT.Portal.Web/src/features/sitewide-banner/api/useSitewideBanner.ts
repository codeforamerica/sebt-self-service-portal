import { useQuery } from '@tanstack/react-query'

import { ApiError, apiFetch } from '@/api'

import { SitewideBannerResponseSchema, type SitewideBannerResponse } from './schema'

// Poll so a tab the user is looking at picks up a banner toggle within about a minute
// (background tabs pause polling and catch up on focus). The backend itself only
// refreshes its config every ~90s, so polling faster buys nothing.
const REFETCH_INTERVAL_MS = 60_000

// How long the last successful fetch stays trustworthy once polls start failing.
// Beyond it the banner hides (fails closed) rather than keep showing state ops may
// no longer control.
const STALE_AFTER_MS = 5 * REFETCH_INTERVAL_MS

async function fetchSitewideBanner(): Promise<SitewideBannerResponse> {
  return apiFetch<SitewideBannerResponse>('/features/sitewide-banner', {
    schema: SitewideBannerResponseSchema
  })
}

/**
 * Polls the sitewide banner state. `isStale` turns true once poll failures have
 * outlasted the last success by the tolerance.
 */
export function useSitewideBanner() {
  const query = useQuery({
    queryKey: ['sitewideBanner'],
    queryFn: fetchSitewideBanner,
    refetchInterval: REFETCH_INTERVAL_MS,
    retry: (failureCount, error) => {
      // Don't retry client errors (4xx)
      if (error instanceof ApiError && error.status >= 400 && error.status < 500) {
        return false
      }
      // Retry server errors up to 2 times
      return failureCount < 2
    },
    retryDelay: (attemptIndex) => Math.min(1000 * 2 ** attemptIndex, 10000)
  })

  // errorUpdatedAt is 0 until a fetch fails and advances on each failed poll, so this
  // only turns true once failures have outlasted the last success by the tolerance.
  const isStale = query.errorUpdatedAt - query.dataUpdatedAt > STALE_AFTER_MS

  return { ...query, isStale }
}
