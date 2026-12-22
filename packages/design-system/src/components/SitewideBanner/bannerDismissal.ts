import type { SitewideBannerState } from './types'

/** Identifies the banner content a visitor dismissed; a copy or type change yields a new one. */
export function dismissalFingerprint(banner: SitewideBannerState): string {
  return JSON.stringify([banner.message, banner.type ?? 'info'])
}

export function readDismissedFingerprint(storageKey: string): string | null {
  if (typeof window === 'undefined') {
    return null
  }

  try {
    return window.sessionStorage.getItem(storageKey)
  } catch {
    return null
  }
}

export function rememberDismissedFingerprint(storageKey: string, fingerprint: string): void {
  if (typeof window === 'undefined') {
    return
  }

  try {
    window.sessionStorage.setItem(storageKey, fingerprint)
  } catch {
    // Storage unavailable (e.g. private mode): the dismissal still holds until reload.
  }
}
