import { mkdtempSync, mkdirSync, rmSync, writeFileSync } from 'fs'
import { tmpdir } from 'os'
import { join } from 'path'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import {
  LOCAL_FONTS_MAP,
  assertFontsAvailable,
  assertLocalFontFilesExist,
  extractFonts,
  generateFontsTs,
  localFontsFor
} from './generate-fonts.js'

describe('extractFonts', () => {
  it('maps the sans typeface to body and the serif typeface to heading', () => {
    const result = extractFonts({
      theme: {
        'theme-font-type-sans': { $value: 'Atkinson Hyperlegible' },
        'theme-font-type-serif': { $value: 'Museo Slab' }
      }
    })

    expect(result).toEqual({ body: 'atkinson hyperlegible', heading: 'museo slab' })
  })

  it('returns equal body and heading when one typeface fills both roles', () => {
    const result = extractFonts({
      theme: {
        'theme-font-type-sans': { $value: 'Urbanist' },
        'theme-font-type-serif': { $value: 'Urbanist' }
      }
    })

    expect(result).toEqual({ body: 'urbanist', heading: 'urbanist' })
  })

  it('returns nulls when no typefaces are declared', () => {
    expect(extractFonts({ theme: {} })).toEqual({ body: null, heading: null })
    expect(extractFonts({})).toEqual({ body: null, heading: null })
  })
})

describe('generateFontsTs', () => {
  it('emits next/font/local for the vendored Urbanist body font bound to --font-primary', () => {
    const out = generateFontsTs({ body: 'urbanist', heading: 'urbanist' }, 'dc')

    // Vendored locally (see LOCAL_FONTS_MAP) rather than fetched via next/font/google,
    // since the build-time fetch to fonts.gstatic.com is unreliable in CI.
    expect(out).toContain("from 'next/font/local'")
    expect(out).toContain('Urbanist-Variable.woff2')
    expect(out).toContain("variable: '--font-primary'")
    expect(out).toContain('export const primaryFont')
  })

  it('aliases headingFont to primaryFont when body and heading share a typeface', () => {
    const out = generateFontsTs({ body: 'urbanist', heading: 'urbanist' }, 'dc')

    expect(out).toContain('export const headingFont = primaryFont')
    expect(out).not.toContain("variable: '--font-heading'")
  })

  it('emits a separate heading loader bound to --font-heading when body and heading differ', () => {
    const out = generateFontsTs({ body: 'atkinson hyperlegible', heading: 'museo slab' }, 'co')

    // Body: Atkinson Hyperlegible Next via vendored next/font/local, bound to --font-primary
    expect(out).toContain("from 'next/font/local'")
    expect(out).toContain('AtkinsonHyperlegibleNext-Variable.woff2')
    expect(out).toContain("variable: '--font-primary'")
    expect(out).toContain('export const primaryFont')

    // Heading: Museo Slab via next/font/local bound to --font-heading
    expect(out).toContain('Museo_Slab_500_2-webfont.woff2')
    expect(out).toContain("variable: '--font-heading'")
    expect(out).toContain('export const headingFont')
    expect(out).not.toContain('export const headingFont = primaryFont')
  })

  it('imports next/font/local exactly once when both body and heading resolve to local fonts', () => {
    const out = generateFontsTs({ body: 'atkinson hyperlegible', heading: 'museo slab' }, 'co')

    expect(out.match(/from 'next\/font\/local'/g)).toHaveLength(1)
    expect(out).not.toContain("from 'next/font/google'")
  })

  it('falls back to system fonts but still exports both fonts for an unknown typeface', () => {
    const out = generateFontsTs({ body: 'some unknown font', heading: 'some unknown font' }, 'co')

    expect(out).toContain('export const primaryFont')
    expect(out).toContain('export const headingFont')
    expect(out).not.toContain("from 'next/font/google'")
    expect(out).not.toContain("from 'next/font/local'")
  })

  it('emits the empty-state stub for both fonts when no typefaces are declared', () => {
    const out = generateFontsTs({ body: null, heading: null }, 'co')

    expect(out).toContain('export const primaryFont')
    expect(out).toContain('export const headingFont')
    expect(out).not.toContain("from 'next/font/google'")
    expect(out).not.toContain("from 'next/font/local'")
  })

  it('names the in-repo token file as its source by default', () => {
    const out = generateFontsTs({ body: 'urbanist', heading: 'urbanist' }, 'co')
    expect(out).toContain(' * Source: design/states/co.json\n')
  })

  it('names the given source when tokens come from elsewhere', () => {
    const out = generateFontsTs({ body: 'urbanist', heading: 'urbanist' }, 'co', '$EXTERNAL_TOKENS_DIR_CO/co.json')
    expect(out).toContain(' * Source: $EXTERNAL_TOKENS_DIR_CO/co.json\n')
  })
})

describe('assertLocalFontFilesExist', () => {
  it('does not throw when the referenced local font file exists', () => {
    const root = mkdtempSync(join(tmpdir(), 'generate-fonts-test-'))
    mkdirSync(join(root, 'public', 'fonts', 'urbanist'), { recursive: true })
    writeFileSync(join(root, 'public', 'fonts', 'urbanist', 'Urbanist-Variable.woff2'), '')

    expect(() => assertLocalFontFilesExist(['urbanist'], join(root, 'design'))).not.toThrow()
  })

  it('throws a clear error when a local font file is missing', () => {
    const root = mkdtempSync(join(tmpdir(), 'generate-fonts-test-'))

    expect(() => assertLocalFontFilesExist(['urbanist'], join(root, 'design'))).toThrow(
      /Urbanist-Variable\.woff2/
    )
  })

  it('ignores null/unmapped font names', () => {
    const root = mkdtempSync(join(tmpdir(), 'generate-fonts-test-'))

    expect(() => assertLocalFontFilesExist([null, 'some unknown font'], join(root, 'design'))).not.toThrow()
  })
})

describe('fonts from the state repo', () => {
  let fontsDir

  beforeEach(() => {
    fontsDir = mkdtempSync(join(tmpdir(), 'generate-fonts-external-'))
    mkdirSync(join(fontsDir, 'museo-slab'))
    writeFileSync(join(fontsDir, 'museo-slab', 'museo-700.woff2'), '')
    writeFileSync(
      join(fontsDir, 'fonts.yaml'),
      'fonts:\n  Museo Slab:\n    - file: museo-slab/museo-700.woff2\n      weight: 700\n      style: normal\n'
    )
  })

  afterEach(() => {
    rmSync(fontsDir, { recursive: true, force: true })
  })

  const envFor = () => ({ EXTERNAL_FONTS_DIR_CO: fontsDir })

  describe('localFontsFor', () => {
    it("is the portal's hosted fonts when the state has none of its own", () => {
      expect(localFontsFor('co', {})).toEqual(LOCAL_FONTS_MAP)
    })

    it("adds the state's fonts, replacing a hosted family of the same name", () => {
      const fonts = localFontsFor('co', envFor())

      expect(fonts['museo slab'].src).toEqual([
        { path: '../public/fonts/external/co/museo-slab/museo-700.woff2', weight: '700', style: 'normal' }
      ])
      expect(fonts.urbanist).toEqual(LOCAL_FONTS_MAP.urbanist)
    })

    it("leaves other states' fonts alone", () => {
      expect(localFontsFor('dc', envFor())).toEqual(LOCAL_FONTS_MAP)
    })
  })

  it('generateFontsTs loads a state font from where it was copied', () => {
    const out = generateFontsTs(
      { body: 'urbanist', heading: 'museo slab' },
      'co',
      undefined,
      localFontsFor('co', envFor())
    )

    expect(out).toContain("{ path: '../public/fonts/external/co/museo-slab/museo-700.woff2', weight: '700', style: 'normal' }")
    expect(out).not.toContain('Museo_Slab_500_2-webfont.woff2')
  })

  it('assertLocalFontFilesExist checks the files of the map it is given', () => {
    const root = mkdtempSync(join(tmpdir(), 'generate-fonts-test-'))

    expect(() =>
      assertLocalFontFilesExist(['museo slab'], join(root, 'design'), localFontsFor('co', envFor()))
    ).toThrow(/fonts\/external\/co\/museo-slab\/museo-700\.woff2/)
  })
})

describe('assertFontsAvailable', () => {
  it('accepts hosted, Google and missing font names', () => {
    expect(() => assertFontsAvailable(['urbanist', 'inter', null], LOCAL_FONTS_MAP)).not.toThrow()
  })

  it('throws for a font the portal does not host', () => {
    expect(() => assertFontsAvailable(['urbanist', 'comic neue'], LOCAL_FONTS_MAP)).toThrow(
      'The tokens name the font "comic neue", which the portal does not host. ' +
        "List its files in the state repo's fonts/fonts.yaml, or choose a hosted font."
    )
  })
})
