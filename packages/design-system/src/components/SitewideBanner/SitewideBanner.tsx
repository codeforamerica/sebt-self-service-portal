'use client'

import { useTranslation } from 'react-i18next'
import { Alert } from '../ui/Alert'
import { resolveSitewideBannerMessage } from './resolveSitewideBannerMessage'
import type { SitewideBannerState } from './types'

export interface SitewideBannerProps {
  banner: SitewideBannerState | null
  /** Key in the 'common' namespace holding the default copy shown when no override applies. */
  contentKey?: string
}

/**
 * Presentational sitewide banner. Each app resolves the banner state its own way and
 * passes it in; this component owns copy selection and the alert presentation.
 */
export function SitewideBanner({ banner, contentKey }: SitewideBannerProps) {
  // useTranslation subscribes this component to language changes, so the banner
  // re-resolves its copy when the user switches languages.
  const { t, i18n } = useTranslation('common')

  if (!banner) {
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

  return (
    <Alert
      variant={banner.type ?? 'info'}
      className="margin-top-0"
    >
      {message}
    </Alert>
  )
}
