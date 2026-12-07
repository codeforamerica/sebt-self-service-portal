import { describe, expect, it } from 'vitest'

import { SitewideBannerResponseSchema } from './schema'

describe('SitewideBannerResponseSchema', () => {
  it('parses a full payload', () => {
    const result = SitewideBannerResponseSchema.parse({
      enabled: true,
      message: { en: 'Hello', es: 'Hola' },
      type: 'warning'
    })
    expect(result).toEqual({ enabled: true, message: { en: 'Hello', es: 'Hola' }, type: 'warning' })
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
