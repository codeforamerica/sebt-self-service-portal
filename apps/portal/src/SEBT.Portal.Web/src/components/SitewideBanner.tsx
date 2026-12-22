'use client'

import { useSitewideBanner } from '@/features/sitewide-banner'
import { SitewideBanner as SharedSitewideBanner } from '@sebt/design-system/client'
import { usePathname } from 'next/navigation'
import { useEffect } from 'react'

/**
 * Portal data source for the shared sitewide banner. Hides while loading, with no data,
 * or once poll failures make the last-known state untrustworthy.
 */
export function SitewideBanner() {
  const { data, error, isStale } = useSitewideBanner()
  const pathname = usePathname()

  useEffect(() => {
    if (!error) {
      return
    }
    if (data && !isStale) {
      // A poll failed but the last successful state is recent enough to trust;
      // keep showing it so a transient blip doesn't blank a real notice.
      console.warn('Sitewide banner poll failed; showing last-known state.', error)
    } else {
      // Fail closed (no banner): nothing trustworthy to show, either because no
      // fetch has succeeded yet or failures outlasted the staleness tolerance.
      console.warn('Sitewide banner state unavailable or stale; hiding banner.', error)
    }
  }, [error, data, isStale])

  return (
    <SharedSitewideBanner
      banner={data && !isStale ? data : null}
      contentKey="alertPortal"
      pathname={pathname}
      dismissStorageKey="sitewideBanner_portalDismissed"
    />
  )
}
