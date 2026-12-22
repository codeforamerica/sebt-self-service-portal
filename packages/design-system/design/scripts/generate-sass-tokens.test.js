import { execFileSync, spawnSync } from 'child_process'
import { mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'fs'
import { tmpdir } from 'os'
import { dirname, join } from 'path'
import { fileURLToPath } from 'url'
import { afterEach, describe, expect, it } from 'vitest'
import {
  SEMANTIC_COMPONENT_TOKENS,
  extractSemanticTokens,
  generateSemanticContent,
  generateStateContent,
  generateSettingsContent,
  processThemeTokens,
  writeFileAtomic
} from './generate-sass-tokens.js'
import { STATE_CODES } from '../../src/lib/state.ts'
import { resolveStateTokens } from './state-token-source.js'

const __dirname = dirname(fileURLToPath(import.meta.url))

const loadTokens = state => JSON.parse(readFileSync(resolveStateTokens(state).path, 'utf8'))

const color = value => ({ $type: 'color', $value: value })

/** A complete semantic token set mirroring the DC mapping. */
const fullSemanticSet = {
  'theme-button-bg': color('{theme-secondary}'),
  'theme-button-bg-hover': color('{theme-secondary-dark}'),
  'theme-button-bg-active': color('{theme-secondary-darker}'),
  'theme-button-text': color('{ink}'),
  'theme-button-outline-bg': color('{white}'),
  'theme-button-outline-border': color('{theme-secondary}'),
  'theme-button-outline-border-hover': color('{theme-secondary-dark}'),
  'theme-button-outline-border-active': color('{theme-secondary-darker}'),
  'theme-button-outline-text': color('{ink}'),
  'theme-button-outline-bg-hover': color('{theme-secondary-lighter}'),
  'theme-button-outline-bg-active': color('{theme-secondary-light}')
}

describe('SEMANTIC_COMPONENT_TOKENS', () => {
  it('lists the 11 button color slots and no USWDS settings', () => {
    expect(SEMANTIC_COMPONENT_TOKENS).toHaveLength(11)
    expect(SEMANTIC_COMPONENT_TOKENS).toContain('theme-button-bg')
    expect(SEMANTIC_COMPONENT_TOKENS).not.toContain('theme-button-border-radius')
  })
})

describe('processThemeTokens', () => {
  it('excludes semantic component tokens from USWDS settings variables', () => {
    const variables = processThemeTokens({
      'theme-primary': color('{cyan-50}'),
      ...fullSemanticSet
    })
    const names = variables.map(v => v.name)
    expect(names).toContain('$theme-color-primary')
    expect(names.filter(n => n.startsWith('$theme-button'))).toEqual([])
  })

  it('still passes theme-button-border-radius through as a USWDS setting', () => {
    const variables = processThemeTokens({
      'theme-button-border-radius': { $type: 'borderRadius', $value: '{pill}' }
    })
    expect(variables.map(v => v.name)).toContain('$theme-button-border-radius')
  })
})

describe('generateSettingsContent', () => {
  it('never emits semantic tokens into the uswds-core settings map', () => {
    const variables = processThemeTokens({
      'theme-primary': color('{cyan-50}'),
      ...fullSemanticSet
    })
    const content = generateSettingsContent('dc', variables, 'test-timestamp', 'design/states/dc.json')
    expect(content).toContain("$theme-color-primary: 'cyan-50'")
    expect(content).not.toContain('theme-button-bg')
  })

  it('names the given source when tokens come from elsewhere', () => {
    const content = generateSettingsContent('co', [], 'test-timestamp', '$EXTERNAL_TOKENS_DIR_CO/co.json')
    expect(content).toContain('// Source: $EXTERNAL_TOKENS_DIR_CO/co.json\n')
  })
})

describe('extractSemanticTokens', () => {
  it('fails when a state defines zero semantic tokens, listing all 11', () => {
    const zeroTokens = { 'theme-primary': color('{cyan-50}') }
    expect(() => extractSemanticTokens(zeroTokens)).toThrowError(/0 of 11/)
    expect(() => extractSemanticTokens(zeroTokens)).toThrowError(/theme-button-bg/)
    expect(() => extractSemanticTokens(zeroTokens)).toThrowError(/theme-button-outline-bg-active/)
  })

  it('extracts a complete set, stripping the theme- prefix from role references', () => {
    const { variables, missing } = extractSemanticTokens(fullSemanticSet)
    expect(missing).toEqual([])
    const byName = Object.fromEntries(variables.map(v => [v.name, v.value]))
    expect(byName['$theme-button-bg']).toBe("'secondary'")
    expect(byName['$theme-button-bg-hover']).toBe("'secondary-dark'")
    expect(byName['$theme-button-text']).toBe("'ink'")
    expect(byName['$theme-button-outline-bg']).toBe("'white'")
    expect(byName['$theme-button-outline-bg-hover']).toBe("'secondary-lighter'")
  })

  it('keeps system token references unchanged apart from quoting', () => {
    const set = { ...fullSemanticSet, 'theme-button-bg': color('{gold-20v}') }
    const { variables } = extractSemanticTokens(set)
    const bg = variables.find(v => v.name === '$theme-button-bg')
    expect(bg.value).toBe("'gold-20v'")
  })

  it('fails a partial set, naming every missing token', () => {
    const partial = { 'theme-button-bg': color('{theme-secondary}') }
    expect(() => extractSemanticTokens(partial)).toThrowError(/theme-button-bg-hover/)
    expect(() => extractSemanticTokens(partial)).toThrowError(/theme-button-outline-bg-active/)
  })

  it('rejects raw hex values, naming the token and the value', () => {
    const set = { ...fullSemanticSet, 'theme-button-bg': color('#B50909') }
    expect(() => extractSemanticTokens(set)).toThrowError(/theme-button-bg/)
    expect(() => extractSemanticTokens(set)).toThrowError(/#B50909/)
  })
})

describe('generateSemanticContent', () => {
  it('emits one SASS variable per token with a do-not-edit header', () => {
    const { variables } = extractSemanticTokens(fullSemanticSet)
    const content = generateSemanticContent('dc', variables, 'test-timestamp', 'design/states/dc.json')
    expect(content).toContain('DO NOT EDIT DIRECTLY')
    expect(content).toContain("$theme-button-bg: 'secondary';")
    expect(content).toContain("$theme-button-outline-bg-active: 'secondary-light';")
  })

  it('names the given source when tokens come from elsewhere', () => {
    const content = generateSemanticContent('co', [], 'test-timestamp', '$EXTERNAL_TOKENS_DIR_CO/co.json')
    expect(content).toContain('// Source: $EXTERNAL_TOKENS_DIR_CO/co.json\n')
  })
})

describe('real state token files', () => {
  it.each(STATE_CODES)('%s.json produces USWDS settings without semantic leakage', state => {
    const stateJson = loadTokens(state)
    const variables = processThemeTokens(stateJson.theme)
    const names = variables.map(v => v.name)
    expect(names).toContain('$theme-color-secondary')
    expect(names.filter(n => n.startsWith('$theme-button') && n !== '$theme-button-border-radius')).toEqual([])
  })

  it('dc.json defines the complete semantic set following the secondary ladder', () => {
    const { variables, missing } = extractSemanticTokens(loadTokens('dc').theme)
    expect(missing).toEqual([])
    const byName = Object.fromEntries(variables.map(v => [v.name, v.value]))
    expect(byName['$theme-button-bg']).toBe("'secondary'")
    expect(byName['$theme-button-text']).toBe("'ink'")
    expect(byName['$theme-button-outline-bg-active']).toBe("'secondary-light'")
  })

  it('co.json defines the complete semantic set following the primary ladder', () => {
    const { variables, missing } = extractSemanticTokens(loadTokens('co').theme)
    expect(missing).toEqual([])
    const byName = Object.fromEntries(variables.map(v => [v.name, v.value]))
    expect(byName['$theme-button-bg']).toBe("'primary'")
    expect(byName['$theme-button-text']).toBe("'white'")
    expect(byName['$theme-button-outline-bg-hover']).toBe("'primary-lightest'")
  })
})

describe('output', () => {
  const tempDirs = []
  const makeTempDir = () => {
    const dir = mkdtempSync(join(tmpdir(), 'sass-tokens-test-'))
    tempDirs.push(dir)
    return dir
  }
  afterEach(() => {
    for (const dir of tempDirs.splice(0)) rmSync(dir, { recursive: true, force: true })
  })

  it('writeFileAtomic replaces the file and leaves no temp file behind', () => {
    const dir = makeTempDir()
    const target = join(dir, '_partial.scss')
    writeFileSync(target, 'old', 'utf8')

    writeFileAtomic(target, 'new')

    expect(readFileSync(target, 'utf8')).toBe('new')
    expect(readdirSync(dir)).toEqual(['_partial.scss'])
  })

  it('writes the partials to SASS_OUTPUT_DIR when it is set', () => {
    const dir = makeTempDir()

    execFileSync('node', [join(__dirname, 'generate-sass-tokens.js')], {
      env: { ...process.env, STATE: 'co', SASS_OUTPUT_DIR: dir },
      stdio: 'pipe'
    })

    expect(readdirSync(dir).sort()).toEqual([
      '_uswds-settings.scss',
      '_uswds-state.scss',
      '_uswds-theme-co.scss',
      '_uswds-theme-semantic.scss'
    ])
    expect(readFileSync(join(dir, '_uswds-theme-semantic.scss'), 'utf8')).toContain(
      'Source: design/states/co.json'
    )
    expect(readFileSync(join(dir, '_uswds-state.scss'), 'utf8')).toContain('@forward "states/co";')
  })

  it('inlines the state styles from EXTERNAL_STYLES_DIR_{STATE} when it is set', () => {
    const dir = makeTempDir()
    const stylesDir = makeTempDir()
    writeFileSync(join(stylesDir, '_co.scss'), "@use 'uswds-core' as *;\n.external {}\n")

    execFileSync('node', [join(__dirname, 'generate-sass-tokens.js')], {
      env: { ...process.env, STATE: 'co', SASS_OUTPUT_DIR: dir, EXTERNAL_STYLES_DIR_CO: stylesDir },
      stdio: 'pipe'
    })

    const content = readFileSync(join(dir, '_uswds-state.scss'), 'utf8')
    expect(content).toContain("@use 'uswds-core' as *;\n.external {}\n")
    expect(content).not.toContain('@forward')
    expect(content).toContain('Source: $EXTERNAL_STYLES_DIR_CO/_co.scss')
  })

  it('fails rather than using the in-repo styles when the external styles file is missing', () => {
    const dir = makeTempDir()

    const result = spawnSync('node', [join(__dirname, 'generate-sass-tokens.js')], {
      env: { ...process.env, STATE: 'co', SASS_OUTPUT_DIR: dir, EXTERNAL_STYLES_DIR_CO: dir },
      encoding: 'utf8'
    })

    expect(result.status).toBe(1)
    expect(result.stdout + result.stderr).toContain('EXTERNAL_STYLES_DIR_CO is set, but _co.scss was not found')
  })
})

describe('generateStateContent', () => {
  it('forwards the in-repo state partial and names its source', () => {
    const content = generateStateContent('co', {
      path: '/unused',
      label: 'design/sass/states/_co.scss',
      external: false
    })

    expect(content).toContain('@forward "states/co";')
    expect(content).toContain('Source: design/sass/states/_co.scss')
  })

  it('inlines an external state file, since bundlers refuse files outside the project', () => {
    const dir = mkdtempSync(join(tmpdir(), 'sass-tokens-test-'))
    try {
      writeFileSync(join(dir, '_co.scss'), '.external {}\n')

      const content = generateStateContent('co', {
        path: join(dir, '_co.scss'),
        label: '$EXTERNAL_STYLES_DIR_CO/_co.scss',
        external: true
      })

      expect(content).toContain('.external {}\n')
      expect(content).not.toContain('@forward')
    } finally {
      rmSync(dir, { recursive: true, force: true })
    }
  })

  it('drops a byte order mark from an inlined external file', () => {
    const dir = mkdtempSync(join(tmpdir(), 'sass-tokens-test-'))
    try {
      writeFileSync(join(dir, '_co.scss'), '\uFEFF.external {}\n')

      const content = generateStateContent('co', {
        path: join(dir, '_co.scss'),
        label: '$EXTERNAL_STYLES_DIR_CO/_co.scss',
        external: true
      })

      expect(content).not.toContain('\uFEFF')
      expect(content).toContain('.external {}\n')
    } finally {
      rmSync(dir, { recursive: true, force: true })
    }
  })

  it('emits no rules for a state without styles', () => {
    expect(generateStateContent('demo', null)).not.toContain('@forward')
  })
})
