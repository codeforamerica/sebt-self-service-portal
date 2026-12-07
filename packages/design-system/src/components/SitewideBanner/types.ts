export type SitewideBannerType = 'info' | 'success' | 'warning' | 'error'

export type SitewideBannerState = {
  enabled: boolean
  // Per-language override copy keyed by ISO language code, e.g. { en: '...', es: '...' }.
  message: Record<string, string>
  type?: SitewideBannerType
}
