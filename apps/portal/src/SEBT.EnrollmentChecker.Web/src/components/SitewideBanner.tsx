'use client'

import { useCheckerFeatures } from '@/features/maintenance/hooks/useCheckerFeatures'
import { getEnrollmentConfig } from '@/lib/stateConfig'
import type { SitewideBannerState } from '@sebt/design-system'
import { SitewideBanner as SharedSitewideBanner } from '@sebt/design-system/client'
import { usePathname } from 'next/navigation'
import { useEffect } from 'react'

/**
 * Checker data source for the shared sitewide banner. Prefers the sitewide banner and
 * falls back to the legacy maintenance banner (shown as a warning, as before) so a newer
 * checker against an older API keeps showing the notice.
 */
export function SitewideBanner() {
  const { apiBaseUrl } = getEnrollmentConfig()
  const { data, error, isStale } = useCheckerFeatures(apiBaseUrl)
  const pathname = usePathname()

  useEffect(() => {
    if (!error) {
      return
    }
    if (data && !isStale) {
      // A poll failed but the last successful state is recent enough to trust;
      // keep showing it so a transient blip doesn't blank a real notice.
      console.warn('Features poll failed; showing last-known sitewide banner state.', error)
    } else {
      // Fail closed (no banner): nothing trustworthy to show, either because no
      // fetch has succeeded yet or failures outlasted the staleness tolerance.
      console.warn('Sitewide banner state unavailable or stale; hiding banner.', error)
    }
  }, [error, data, isStale])

  let banner: SitewideBannerState | null = null
  if (data && !isStale) {
    banner =
      data.sitewideBanner ??
      (data.maintenanceBanner ? { ...data.maintenanceBanner, type: 'warning' } : null)
  }

  return (
    <SharedSitewideBanner
      banner={banner}
      contentKey="alertChecker"
      pathname={pathname}
      dismissStorageKey="sitewideBanner_checkerDismissed"
    />
  )
}
