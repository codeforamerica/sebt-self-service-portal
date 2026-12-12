import { afterEach, describe, expect, it, vi } from 'vitest'
import { resolveSitewideBannerMessage } from './resolveSitewideBannerMessage'

const EN = 'The checker may be unavailable due to maintenance.'
const ES = 'El verificador puede no estar disponible debido a mantenimiento.'
const SHEET = 'Content sheet copy.'

describe('resolveSitewideBannerMessage', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('returns null when the banner is disabled, even with overrides and a fallback', () => {
    expect(resolveSitewideBannerMessage(false, { en: EN, es: ES }, 'en', SHEET)).toBeNull()
  })

  it('returns the override for the active language', () => {
    expect(resolveSitewideBannerMessage(true, { en: EN, es: ES }, 'es', SHEET)).toBe(ES)
  })

  it('matches regional language variants to their base language', () => {
    expect(resolveSitewideBannerMessage(true, { en: EN, es: ES }, 'es-US', null)).toBe(ES)
  })

  it('matches config keys case-insensitively', () => {
    expect(resolveSitewideBannerMessage(true, { En: EN, Es: ES }, 'es', null)).toBe(ES)
  })

  it('falls back to the English override when the active language has none', () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {})
    expect(resolveSitewideBannerMessage(true, { en: EN }, 'es', SHEET)).toBe(EN)
    expect(warn).toHaveBeenCalledOnce()
  })

  it('defaults to English when the language is undefined', () => {
    expect(resolveSitewideBannerMessage(true, { en: EN, es: ES }, undefined, null)).toBe(EN)
  })

  it('uses the content fallback when there are no overrides', () => {
    expect(resolveSitewideBannerMessage(true, {}, 'es', SHEET)).toBe(SHEET)
  })

  it('treats blank overrides as missing and uses the content fallback', () => {
    expect(resolveSitewideBannerMessage(true, { en: '   ', es: '' }, 'es', SHEET)).toBe(SHEET)
  })

  it('returns null and warns when no override and no fallback exist', () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {})
    expect(resolveSitewideBannerMessage(true, {}, 'en', null)).toBeNull()
    expect(warn).toHaveBeenCalledOnce()
  })

  it('returns null when the content fallback is blank', () => {
    vi.spyOn(console, 'warn').mockImplementation(() => {})
    expect(resolveSitewideBannerMessage(true, {}, 'en', '  ')).toBeNull()
    expect(resolveSitewideBannerMessage(true, { en: ' ' }, 'en', undefined)).toBeNull()
  })
})
