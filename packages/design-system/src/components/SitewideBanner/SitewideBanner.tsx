'use client'

import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '../ui/Alert'
import {
  dismissalFingerprint,
  readDismissedFingerprint,
  rememberDismissedFingerprint
} from './bannerDismissal'
import { pathMatchesPages } from './pathMatchesPages'
import { resolveSitewideBannerMessage } from './resolveSitewideBannerMessage'
import type { SitewideBannerState } from './types'

const CLOSE_LABEL_KEY = 'alertClose'
const REGION_LABEL_KEY = 'alertLabel'

export interface SitewideBannerProps {
  banner: SitewideBannerState | null
  /** Key in the 'common' namespace holding the default copy shown when no override applies. */
  contentKey?: string
  /** Current app-relative path, matched against the banner's `pages`. */
  pathname: string
  /** sessionStorage key remembering which banner content was dismissed on this surface. */
  dismissStorageKey: string
}

/**
 * Presentational sitewide banner. Each app resolves the banner state its own way and
 * passes it in; this component owns copy selection, page targeting, dismissal and the
 * alert presentation.
 */
export function SitewideBanner({
  banner,
  contentKey,
  pathname,
  dismissStorageKey
}: SitewideBannerProps) {
  // useTranslation subscribes this component to language changes, so the banner
  // re-resolves its copy when the user switches languages.
  const { t, i18n } = useTranslation('common')

  const [dismissedFingerprint, setDismissedFingerprint] = useState(() =>
    readDismissedFingerprint(dismissStorageKey)
  )

  if (!banner || !pathMatchesPages(pathname, banner.pages)) {
    return null
  }

  const fingerprint = dismissalFingerprint(banner)
  if (dismissedFingerprint === fingerprint) {
    return null
  }

  // i18next returns the key itself when it is missing, so check existence first.
  const fallback = contentKey && i18n.exists(contentKey, { ns: 'common' }) ? t(contentKey) : null
  const message = resolveSitewideBannerMessage(
    banner.enabled,
    banner.message,
    i18n.language,
    fallback
  )

  if (!message) {
    return null
  }

  const dismiss = () => {
    rememberDismissedFingerprint(dismissStorageKey, fingerprint)
    setDismissedFingerprint(fingerprint)
    document.getElementById('main-content')?.focus()
  }
  // The close label is a content-sheet row; without it the banner stays undismissable.
  const canDismiss = banner.dismissible && i18n.exists(CLOSE_LABEL_KEY, { ns: 'common' })
  const dismissProps = canDismiss ? { onDismiss: dismiss, dismissLabel: t(CLOSE_LABEL_KEY) } : {}
  const regionLabel = i18n.exists(REGION_LABEL_KEY, { ns: 'common' })
    ? t(REGION_LABEL_KEY)
    : undefined

  // Like USWDS's site alert: a labelled region read in page order, not announced on every load.
  return (
    <section aria-label={regionLabel}>
      <Alert
        variant={banner.type ?? 'info'}
        className="margin-top-0"
        announce={false}
        {...dismissProps}
      >
        {message}
      </Alert>
    </section>
  )
}
