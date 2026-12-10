import { describe, expect, it } from 'vitest'

import { SitewideBannerResponseSchema } from './schema'

describe('SitewideBannerResponseSchema', () => {
  it('parses a full payload', () => {
    const result = SitewideBannerResponseSchema.parse({
      enabled: true,
      message: { en: 'Hello', es: 'Hola' },
      type: 'warning',
      dismissible: true,
      pages: ['/login']
    })
    expect(result).toEqual({
      enabled: true,
      message: { en: 'Hello', es: 'Hola' },
      type: 'warning',
      dismissible: true,
      pages: ['/login']
    })
  })

  it('defaults dismissible to false and pages to empty when absent', () => {
    const result = SitewideBannerResponseSchema.parse({ enabled: true, message: {} })
    expect(result.dismissible).toBe(false)
    expect(result.pages).toEqual([])
  })

  it('degrades malformed dismissible and pages instead of failing', () => {
    const result = SitewideBannerResponseSchema.safeParse({
      enabled: true,
      message: {},
      dismissible: 'yes',
      pages: 'login'
    })
    expect(result.success).toBe(true)
    expect(result.data?.dismissible).toBe(false)
    expect(result.data?.pages).toEqual([])
  })

  it('defaults the type to info when absent', () => {
    expect(SitewideBannerResponseSchema.parse({ enabled: false, message: {} }).type).toBe('info')
  })

  it('degrades an unknown type to info instead of failing', () => {
    const result = SitewideBannerResponseSchema.safeParse({
      enabled: true,
      message: { en: 'Hello' },
      type: 'emergency'
    })
    expect(result.success).toBe(true)
    expect(result.data?.type).toBe('info')
  })

  it('rejects a payload without the enabled flag', () => {
    expect(SitewideBannerResponseSchema.safeParse({ message: {} }).success).toBe(false)
  })
})
