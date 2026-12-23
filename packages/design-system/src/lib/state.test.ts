import { afterEach, describe, expect, it, vi } from 'vitest'

import {
  getExternalCheckerAssets,
  getPortalMetadataDescription,
  getSiteDisplayName,
  getStateConfig,
  STATE_CODES,
  type StateCode
} from './state'

describe('getStateConfig — supportedLanguages', () => {
  it('omits Amharic from the CO config', () => {
    expect(getStateConfig('co').supportedLanguages).not.toContain('am')
  })

  it('exposes only English and Spanish for CO', () => {
    expect(getStateConfig('co').supportedLanguages).toEqual(['en', 'es'])
  })

  it('includes Amharic in the DC config', () => {
    expect(getStateConfig('dc').supportedLanguages).toContain('am')
  })

  it('exposes English, Spanish, and Amharic for DC', () => {
    expect(getStateConfig('dc').supportedLanguages).toEqual(['en', 'es', 'am'])
  })
})

describe('getSiteDisplayName', () => {
  it('returns Colorado Summer EBT for CO', () => {
    expect(getSiteDisplayName('co')).toBe('Colorado Summer EBT')
  })

  it('returns District of Columbia SUN Bucks for DC', () => {
    expect(getSiteDisplayName('dc')).toBe('District of Columbia SUN Bucks')
  })
})

describe('getPortalMetadataDescription', () => {
  it('describes benefit management for CO', () => {
    expect(getPortalMetadataDescription('co')).toBe('Manage your CO Summer EBT benefits online.')
  })

  it('describes benefit management for DC', () => {
    expect(getPortalMetadataDescription('dc')).toBe(
      'Manage your DC SUN Bucks (Summer EBT) benefits online. Check enrollment, benefit expiration, and EBT card status for your students.'
    )
  })

  it.each(STATE_CODES)('keeps SEO copy free of application references for %s', (state) => {
    expect(getPortalMetadataDescription(state).toLowerCase()).not.toMatch(/apply|application/)
  })
})

describe('getStateConfig — card identification', () => {
  it('identifies DC cards by child name', () => {
    expect(getStateConfig('dc').cardIdentifier).toBe('childName')
  })

  it('identifies CO cards by the last four card digits', () => {
    expect(getStateConfig('co').cardIdentifier).toBe('cardLastFour')
  })
})

describe('getStateConfig — co-loaded benefits', () => {
  it('enables co-loaded benefit screens for DC', () => {
    expect(getStateConfig('dc').hasCoLoadedBenefits).toBe(true)
  })

  it('disables co-loaded benefit screens for CO', () => {
    expect(getStateConfig('co').hasCoLoadedBenefits).toBe(false)
  })
})

describe('getStateConfig — address', () => {
  it('configures DC address behavior', () => {
    expect(getStateConfig('dc').address).toEqual({
      defaultCity: 'Washington',
      defaultState: 'DC',
      showStreetAddressHint: true,
      notFoundAction: 'contactUs',
      showAbbreviatedNotice: true,
      autocompletePreferStates: 'DC;VA;MD'
    })
  })

  it('configures CO address behavior', () => {
    expect(getStateConfig('co').address).toEqual({
      defaultCity: '',
      defaultState: 'CO',
      showStreetAddressHint: false,
      notFoundAction: 'useEnteredAddress',
      showAbbreviatedNotice: false,
      autocompletePreferStates: 'CO'
    })
  })
})

describe('STATE_CODES', () => {
  it.each(STATE_CODES)('has a complete registry entry for %s', (state) => {
    const config = getStateConfig(state)
    expect(config.name).toBeTruthy()
    expect(config.links.help.sebtMainSite).toBeTruthy()
    expect(config.assets.logo.src).toContain(`/images/states/${state}/`)
    expect(config.assets.icons.translate).toBeTruthy()
  })
})

describe('getStateConfig with images from the state repo', () => {
  const external = {
    co: {
      logo: { src: '/images/external/co/logo.svg', width: 287, height: 33 },
      icons: { faqs: '/images/external/co/icons/faqs.svg' },
      checker: { formCard: '/images/external/co/checker/icon-form-card.svg' }
    }
  }

  afterEach(() => {
    vi.unstubAllEnvs()
  })

  it('uses the state repo assets in place of the in-repo ones', () => {
    vi.stubEnv('SEBT_EXTERNAL_STATE_ASSETS', JSON.stringify(external))

    expect(getStateConfig('co').assets.logo).toEqual(external.co.logo)
  })

  it('uses the state repo seal, with its alt text, when it has one', () => {
    const seal = { src: '/images/external/co/seal.svg', width: 136, height: 28, alt: 'State seal' }
    vi.stubEnv('SEBT_EXTERNAL_STATE_ASSETS', JSON.stringify({ co: { ...external.co, seal } }))

    expect(getStateConfig('co').assets.seal).toEqual(seal)
  })

  it('returns the same config object on every call', () => {
    vi.stubEnv('SEBT_EXTERNAL_STATE_ASSETS', JSON.stringify(external))

    expect(getStateConfig('co')).toBe(getStateConfig('co'))
  })

  it('never falls back to the in-repo seal when the state repo has none', () => {
    vi.stubEnv('SEBT_EXTERNAL_STATE_ASSETS', JSON.stringify(external))

    expect(getStateConfig('co').assets.seal).toBeUndefined()
  })

  it('fills icons the state repo leaves out from the shared set, not the in-repo state icons', () => {
    vi.stubEnv('SEBT_EXTERNAL_STATE_ASSETS', JSON.stringify(external))

    expect(getStateConfig('co').assets.icons).toEqual({
      translate: '/images/shared/icons/translate_Rounded.svg',
      faqs: '/images/external/co/icons/faqs.svg',
      contact: '/images/shared/icons/contact-icon.svg'
    })
  })

  it('leaves other states on their in-repo assets', () => {
    vi.stubEnv('SEBT_EXTERNAL_STATE_ASSETS', JSON.stringify(external))

    expect(getStateConfig('dc').assets.logo.src).toBe('/images/states/dc/logo.svg')
  })

  it('keeps checker artwork out of the portal assets', () => {
    vi.stubEnv('SEBT_EXTERNAL_STATE_ASSETS', JSON.stringify(external))

    expect(getStateConfig('co').assets).not.toHaveProperty('checker')
  })
})

describe('getExternalCheckerAssets', () => {
  afterEach(() => {
    vi.unstubAllEnvs()
  })

  it('is undefined for a state without external images', () => {
    expect(getExternalCheckerAssets('co')).toBeUndefined()
  })

  it('returns the state repo checker artwork', () => {
    vi.stubEnv(
      'SEBT_EXTERNAL_STATE_ASSETS',
      JSON.stringify({ co: { logo: { src: '/x.svg', width: 1, height: 1 }, checker: { formCard: '/f.svg' } } })
    )

    expect(getExternalCheckerAssets('co')).toEqual({ formCard: '/f.svg' })
  })

  it('is empty, not undefined, when the state repo lists no checker artwork', () => {
    vi.stubEnv(
      'SEBT_EXTERNAL_STATE_ASSETS',
      JSON.stringify({ co: { logo: { src: '/x.svg', width: 1, height: 1 } } })
    )

    expect(getExternalCheckerAssets('co')).toEqual({})
  })
})

describe('getStateConfig links', () => {
  it('holds the DC help links', () => {
    expect(getStateConfig('dc').links.help.faqs).toBe(
      'https://sunbucks.dc.gov/page/sun-bucks-frequently-asked-questions'
    )
  })

  it('holds the CO-only footer links', () => {
    expect(getStateConfig('co').links.footer.generalNotices).toBe(
      'https://www.colorado.gov/general-notices'
    )
  })
})

describe('getStateConfig maintenanceActionLayout', () => {
  it('defaults to a row of buttons for DC', () => {
    expect(getStateConfig('dc').maintenanceActionLayout).toBe('row')
  })

  it('stacks the buttons for CO', () => {
    expect(getStateConfig('co').maintenanceActionLayout).toBe('stacked')
  })
})

describe('getStateConfig shared icons', () => {
  it('falls back to the shared translate icon when a state has none of its own', () => {
    expect(getStateConfig('dc').assets.icons.translate).toBe(
      '/images/shared/icons/translate_Rounded.svg'
    )
  })

  it('uses the state translate icon when overridden', () => {
    expect(getStateConfig('co').assets.icons.translate).toBe(
      '/images/states/co/icons/translate_Rounded.svg'
    )
  })

  it.each(STATE_CODES)('shares the FAQ and contact icons for %s', (state) => {
    const { icons } = getStateConfig(state).assets
    expect(icons.faqs).toBe('/images/shared/icons/faqs-icon.svg')
    expect(icons.contact).toBe('/images/shared/icons/contact-icon.svg')
  })
})

describe('getStateConfig showLoadingInterstitial', () => {
  it('keeps the blank loading screen for DC', () => {
    expect(getStateConfig('dc').showLoadingInterstitial).toBe(false)
  })

  it('shows the loading interstitial for CO', () => {
    expect(getStateConfig('co').showLoadingInterstitial).toBe(true)
  })
})

describe('getStateConfig loginMode', () => {
  it('uses email one-time-code login for DC', () => {
    expect(getStateConfig('dc').loginMode).toBe('otp')
  })

  it('uses OIDC login for CO', () => {
    expect(getStateConfig('co').loginMode).toBe('oidc')
  })
})

describe('getStateConfig unknown codes', () => {
  it('throws for a code that is not in the registry', () => {
    expect(() => getStateConfig('xx' as StateCode)).toThrow('Unknown state code: xx')
  })

  it('throws for inherited object keys instead of returning a prototype member', () => {
    expect(() => getStateConfig('constructor' as StateCode)).toThrow('Unknown state code: constructor')
    expect(() => getStateConfig('__proto__' as StateCode)).toThrow('Unknown state code: __proto__')
  })
})
