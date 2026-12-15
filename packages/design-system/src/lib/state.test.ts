import { describe, expect, it } from 'vitest'

import {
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

  it.each(['dc', 'co'] as const)('keeps SEO copy free of application references for %s', (state) => {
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
  it('lists every state with a registry entry', () => {
    expect(STATE_CODES).toEqual(['dc', 'co', 'nc'])
    for (const state of STATE_CODES) {
      expect(getStateConfig(state).name).toBeTruthy()
    }
  })
})

describe('getStateConfig — NC', () => {
  it('names North Carolina and its SUN Bucks program', () => {
    const config = getStateConfig('nc')
    expect(config.name).toBe('North Carolina')
    expect(config.programName).toBe('SUN Bucks')
    expect(getSiteDisplayName('nc')).toBe('North Carolina SUN Bucks')
  })

  it('offers English and Spanish and signs in through OIDC', () => {
    const config = getStateConfig('nc')
    expect(config.supportedLanguages).toEqual(['en', 'es'])
    expect(config.loginMode).toBe('oidc')
  })

  it('defaults addresses to NC', () => {
    const { address } = getStateConfig('nc')
    expect(address.defaultState).toBe('NC')
    expect(address.autocompletePreferStates).toBe('NC')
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
