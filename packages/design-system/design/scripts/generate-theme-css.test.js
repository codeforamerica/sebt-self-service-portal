import { execFileSync } from 'node:child_process'
import { cpSync, existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { createRequire } from 'node:module'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { STATE_CODES } from '../../src/lib/state.ts'
import { compileStateTheme, fontCss } from './generate-theme-css.js'
import { copyExternalStateFonts } from './state-font-source.js'

const scriptDir = dirname(fileURLToPath(import.meta.url))
const designSystemRoot = resolve(scriptDir, '../..')

/**
 * Contract test: the SCSS font override must reference the same CSS variables the
 * theme generator emits. A mismatch causes a FOUT — the `!important` override
 * resolves to an undefined variable and falls back to the browser's default serif.
 *
 * This caught a real bug once: the generator was updated to emit `--font-primary`
 * while the SCSS still referenced `--font-urbanist`. Both ends are still generated
 * independently, so the contract still needs guarding.
 *
 * It previously lived in the portal at design/fonts.test.ts, where vitest's
 * `src/**` include meant it never actually ran.
 */
describe('theme font contract', () => {
  const scssContent = readFileSync(
    resolve(designSystemRoot, 'design/sass/_uswds-theme-custom-styles.scss'),
    'utf-8'
  )
  // fontCss resolves font files relative to <root>/design/../public, and the
  // woff2 files are vendored in the portal rather than the design system.
  const appRoot = resolve(designSystemRoot, '../../apps/portal/src/SEBT.Portal.Web')

  for (const state of STATE_CODES) {
    it(`${state}: emits every font variable the SCSS references`, () => {
      const { css } = fontCss(state, appRoot)

      const referenced = new Set(
        [...scssContent.matchAll(/var\(\s*(--font-[a-z-]+)/g)].map((m) => m[1])
      )
      expect(referenced.size).toBeGreaterThan(0)
      for (const variable of referenced) {
        expect(css).toContain(`${variable}:`)
      }
    })

    it(`${state}: every preloaded file has a matching @font-face rule`, () => {
      const { css, preload } = fontCss(state, appRoot)

      expect(preload.length).toBeGreaterThan(0)
      for (const href of preload) {
        expect(css).toContain(`url('${href}')`)
      }
    })
  }

  describe('with tokens from an external directory', () => {
    let externalDir

    afterEach(() => {
      vi.unstubAllEnvs()
      rmSync(externalDir, { recursive: true, force: true })
    })

    it('reads the state fonts from EXTERNAL_TOKENS_DIR_{STATE}', () => {
      externalDir = mkdtempSync(join(tmpdir(), 'theme-css-external-'))
      const coTokens = JSON.parse(readFileSync(resolve(designSystemRoot, 'design/states/co.json'), 'utf8'))
      coTokens.theme['theme-font-type-sans'].$value = 'urbanist'
      coTokens.theme['theme-font-type-serif'].$value = 'urbanist'
      writeFileSync(join(externalDir, 'co.json'), JSON.stringify(coTokens))
      vi.stubEnv('EXTERNAL_TOKENS_DIR_CO', externalDir)

      expect(fontCss('co', appRoot).css).toContain("--font-primary:'Urbanist'")
    })

    it('fails on a font the portal does not host', () => {
      externalDir = mkdtempSync(join(tmpdir(), 'theme-css-external-'))
      const coTokens = JSON.parse(readFileSync(resolve(designSystemRoot, 'design/states/co.json'), 'utf8'))
      coTokens.theme['theme-font-type-serif'].$value = 'Comic Neue'
      writeFileSync(join(externalDir, 'co.json'), JSON.stringify(coTokens))
      vi.stubEnv('EXTERNAL_TOKENS_DIR_CO', externalDir)

      expect(() => fontCss('co', appRoot)).toThrow('"comic neue", which the portal does not host')
    })
  })

  describe('with fonts from the state repo', () => {
    let fontsDir
    let tempAppRoot

    afterEach(() => {
      vi.unstubAllEnvs()
      rmSync(fontsDir, { recursive: true, force: true })
      rmSync(tempAppRoot, { recursive: true, force: true })
    })

    // Lists both of CO's token fonts, so no face comes from the portal's own files.
    function writeStateFonts() {
      fontsDir = mkdtempSync(join(tmpdir(), 'theme-css-fonts-'))
      tempAppRoot = mkdtempSync(join(tmpdir(), 'theme-css-app-'))
      writeFileSync(join(fontsDir, 'museo.woff2'), '')
      writeFileSync(join(fontsDir, 'atkinson.woff2'), '')
      writeFileSync(
        join(fontsDir, 'fonts.yaml'),
        [
          'fonts:',
          '  Museo Slab:',
          '    - { file: museo.woff2, weight: 700, style: normal }',
          '  Atkinson Hyperlegible:',
          "    - { file: atkinson.woff2, weight: '200 800', style: normal }"
        ].join('\n')
      )
    }

    it('declares and preloads the copied files from public/fonts/external/{state}', () => {
      writeStateFonts()
      vi.stubEnv('EXTERNAL_FONTS_DIR_CO', fontsDir)
      copyExternalStateFonts(tempAppRoot, process.env)

      const { css, preload } = fontCss('co', tempAppRoot)

      expect(css).toContain(
        "@font-face{font-family:'Museo Slab';src:url('/fonts/external/co/museo.woff2') format('woff2');font-weight:700"
      )
      expect(preload).toEqual(['/fonts/external/co/atkinson.woff2', '/fonts/external/co/museo.woff2'])
    })

    it('fails when the copied files are missing', () => {
      writeStateFonts()
      vi.stubEnv('EXTERNAL_FONTS_DIR_CO', fontsDir)

      expect(() => fontCss('co', tempAppRoot)).toThrow(/fonts\/external\/co\/atkinson\.woff2/)
    })
  })
})

/**
 * The enrollment checker compiles from the shared generated partials while the
 * portal runs this script, so compiling a state must never rewrite them.
 */
describe('compileStateTheme', () => {
  const generatedPartials = [
    '_uswds-settings.scss',
    '_uswds-theme-semantic.scss',
    '_uswds-theme-dc.scss'
  ]
  const readPartials = (dir) =>
    generatedPartials.map((name) => readFileSync(join(dir, name), 'utf8'))
  let sharedSassDir

  afterEach(() => rmSync(sharedSassDir, { recursive: true, force: true }))

  it('compiles the requested state without touching the shared partials', () => {
    sharedSassDir = mkdtempSync(join(tmpdir(), 'theme-css-test-'))
    cpSync(resolve(designSystemRoot, 'design/sass'), sharedSassDir, {
      recursive: true
    })
    execFileSync('node', [join(scriptDir, 'generate-sass-tokens.js')], {
      env: { ...process.env, STATE: 'dc', SASS_OUTPUT_DIR: sharedSassDir },
      stdio: 'pipe'
    })
    const before = readPartials(sharedSassDir)

    let compiled
    const sass = {
      compile(bundlePath, options) {
        const workDir = dirname(bundlePath)
        compiled = {
          workDir,
          loadPaths: options.loadPaths,
          semantic: readFileSync(join(workDir, '_uswds-theme-semantic.scss'), 'utf8')
        }
        return { css: '.compiled{}' }
      }
    }

    const css = compileStateTheme('co', {
      sass,
      sassDir: sharedSassDir,
      loadPaths: ['/deps']
    })

    expect(css).toBe('.compiled{}')
    expect(compiled.semantic).toContain('Source: design/states/co.json')
    expect(compiled.workDir.startsWith(sharedSassDir)).toBe(false)
    expect(compiled.loadPaths).toEqual([compiled.workDir, '/deps'])
    expect(existsSync(compiled.workDir)).toBe(false)
    expect(readPartials(sharedSassDir)).toEqual(before)
  })
})

describe('compileStateTheme with styles from an external directory', () => {
  const appRoot = resolve(designSystemRoot, '../../apps/portal/src/SEBT.Portal.Web')
  let stylesDir

  afterEach(() => {
    vi.unstubAllEnvs()
    rmSync(stylesDir, { recursive: true, force: true })
  })

  it('compiles the state file in EXTERNAL_STYLES_DIR_{STATE} in place of the in-repo partial', () => {
    stylesDir = mkdtempSync(join(tmpdir(), 'theme-css-external-styles-'))
    writeFileSync(
      join(stylesDir, '_co.scss'),
      "@use 'uswds-core' as *;\n[data-state='co'] .external-marker { color: color('black'); }\n"
    )
    vi.stubEnv('EXTERNAL_STYLES_DIR_CO', stylesDir)

    const css = compileStateTheme('co', {
      sass: createRequire(join(appRoot, '/'))('sass-embedded'),
      sassDir: resolve(designSystemRoot, 'design/sass'),
      loadPaths: [join(appRoot, 'node_modules/@uswds/uswds/packages'), join(appRoot, 'node_modules')]
    })

    expect(css).toContain('.external-marker{color:#000}')
    expect(css).not.toContain('Trebuchet MS')
  }, 60_000)
})

describe('a state with no token file', () => {
  const appRoot = resolve(designSystemRoot, '../../apps/portal/src/SEBT.Portal.Web')

  it('gets the shared theme fonts as self-hosted faces', () => {
    const { css, preload } = fontCss('no-such-state', appRoot)

    expect(css).toContain("--font-primary:'Source Sans Pro'")
    expect(css).toContain("--font-heading:'Merriweather'")
    expect(preload.length).toBeGreaterThan(0)
  })
})
