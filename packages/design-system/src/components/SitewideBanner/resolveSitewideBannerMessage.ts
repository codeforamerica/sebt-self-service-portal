/**
 * Decides what text (if any) the sitewide banner renders.
 *
 * Override copy is runtime configuration (AWS AppConfig via the features endpoints), not
 * locale-bundle content, so ops can update it without a deployment. The backend sends a
 * per-language map (e.g. { en: '...', es: '...' }); this function owns the selection and
 * fallback policy.
 *
 * Policy: override in the active language first (regional variants like 'es-US' match
 * their base language, keys match case-insensitively), then the English override, then
 * the content-sheet fallback, otherwise hide the banner. A user's selected language never
 * silently shows another language's override except the English one. Empty or
 * whitespace-only values are treated as missing at every step, so a blank config entry
 * can't render an empty banner and a blank sheet row hides it.
 *
 * @param enabled banner toggle from the backend
 * @param messages per-language override copy from the backend, keyed by ISO language code
 * @param language the active i18next language (e.g. 'en', 'es', 'es-US')
 * @param fallback the content-sheet copy shown when no override applies, if the app has any
 * @returns the text to render, or null to hide the banner
 */
export function resolveSitewideBannerMessage(
  enabled: boolean,
  messages: Record<string, string>,
  language: string | undefined,
  fallback: string | null | undefined
): string | null {
  if (!enabled) {
    return null
  }

  const normalized = new Map<string, string>()
  for (const [key, value] of Object.entries(messages)) {
    if (value.trim() !== '') {
      normalized.set(key.toLowerCase(), value)
    }
  }

  // split() always yields at least one element; the fallback satisfies noUncheckedIndexedAccess
  const baseLanguage = (language ?? 'en').toLowerCase().split('-')[0] ?? 'en'
  const activeMessage = normalized.get(baseLanguage)
  if (activeMessage !== undefined) {
    return activeMessage
  }

  const englishMessage = normalized.get('en')
  if (englishMessage !== undefined) {
    console.warn(
      `No '${baseLanguage}' sitewide banner message in configuration; falling back to 'en'.`
    )
    return englishMessage
  }

  if (fallback?.trim()) {
    return fallback
  }

  console.warn(
    `Sitewide banner is enabled but there is no usable message for '${baseLanguage}' or 'en' and no content fallback; hiding banner.`
  )
  return null
}
