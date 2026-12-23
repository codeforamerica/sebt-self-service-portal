import { spawnSync } from 'node:child_process'
import { existsSync, lstatSync, mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, relative, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'

import { copyExternalStateFonts, resolveExternalStateFonts } from './state-font-source.js'

const scriptDir = dirname(fileURLToPath(import.meta.url))
const repoRoot = resolve(scriptDir, '../../../..')

const FONTS_YAML = `fonts:
  Museo Slab:
    - file: museo-slab/museo-500.woff2
      weight: 500
      style: normal
  atkinson hyperlegible:
    - file: atkinson/atkinson-variable.woff2
      weight: '200 800'
      style: normal
    - file: atkinson/atkinson-italic.woff2
      weight: '200 800'
      style: italic
`
const FONT_FILES = ['museo-slab/museo-500.woff2', 'atkinson/atkinson-variable.woff2', 'atkinson/atkinson-italic.woff2']

let repo
let fontsDir

function writeRepo(fontsYaml = FONTS_YAML) {
  writeFileSync(join(fontsDir, 'fonts.yaml'), fontsYaml)
  for (const file of FONT_FILES) {
    mkdirSync(dirname(join(fontsDir, file)), { recursive: true })
    writeFileSync(join(fontsDir, file), `woff2:${file}`)
  }
}

const envFor = (dir = fontsDir) => ({ EXTERNAL_FONTS_DIR_CO: dir })

beforeEach(() => {
  repo = mkdtempSync(join(tmpdir(), 'sebt-state-fonts-'))
  fontsDir = join(repo, 'fonts')
  mkdirSync(fontsDir)
  writeRepo()
})

afterEach(() => {
  rmSync(repo, { recursive: true, force: true })
})

describe('resolveExternalStateFonts', () => {
  it('returns null when the variable is not set', () => {
    expect(resolveExternalStateFonts('co', {})).toBeNull()
  })

  it('maps each family, lowercased as tokens are read, to faces under public/fonts/external/{state}', () => {
    expect(resolveExternalStateFonts('co', envFor()).fonts).toEqual({
      'museo slab': {
        src: [{ path: '../public/fonts/external/co/museo-slab/museo-500.woff2', weight: '500', style: 'normal' }]
      },
      'atkinson hyperlegible': {
        src: [
          { path: '../public/fonts/external/co/atkinson/atkinson-variable.woff2', weight: '200 800', style: 'normal' },
          { path: '../public/fonts/external/co/atkinson/atkinson-italic.woff2', weight: '200 800', style: 'italic' }
        ]
      }
    })
  })

  it('lists each file to copy, relative to the fonts directory', () => {
    expect(resolveExternalStateFonts('co', envFor()).files.sort()).toEqual([...FONT_FILES].sort())
  })

  it('labels its source without a machine-specific path', () => {
    expect(resolveExternalStateFonts('co', envFor()).label).toBe('$EXTERNAL_FONTS_DIR_CO')
  })

  it('resolves a relative directory against the repository root', () => {
    const source = resolveExternalStateFonts('co', envFor(relative(repoRoot, fontsDir)))

    expect(source.fontsDir).toBe(fontsDir)
  })

  it('accepts a fonts.yaml with no fonts', () => {
    writeRepo('fonts: {}\n')
    expect(resolveExternalStateFonts('co', envFor()).fonts).toEqual({})

    writeRepo('# Fonts the portal does not host.\n')
    expect(resolveExternalStateFonts('co', envFor()).fonts).toEqual({})
  })

  it('throws when the directory has no fonts.yaml', () => {
    rmSync(join(fontsDir, 'fonts.yaml'))

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      'EXTERNAL_FONTS_DIR_CO is set, but fonts.yaml was not found there'
    )
  })

  it('throws when fonts is not a mapping of family names', () => {
    writeRepo('fonts:\n  - museo-slab/museo-500.woff2\n')

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      'fonts.yaml fonts must map each font family to a list of files.'
    )
  })

  it('throws when a family has no list of faces', () => {
    writeRepo('fonts:\n  museo slab:\n    file: museo-slab/museo-500.woff2\n')

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      'fonts.yaml fonts.museo slab must be a list of files, each with file, weight and style.'
    )
  })

  it('throws when a listed file is missing', () => {
    rmSync(join(fontsDir, 'museo-slab/museo-500.woff2'))

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      'fonts.yaml fonts.museo slab[0].file names museo-slab/museo-500.woff2, which was not found in $EXTERNAL_FONTS_DIR_CO'
    )
  })

  it('throws when a listed file is not woff2', () => {
    writeRepo(FONTS_YAML.replace('museo-500.woff2', 'museo-500.ttf'))

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      'fonts.yaml fonts.museo slab[0].file must be a .woff2 file named with letters, digits, - and _.'
    )
  })

  // File paths and family names are written into generated code and CSS.
  it('throws on a file name with characters outside letters, digits, - and _', () => {
    writeFileSync(join(fontsDir, "museo-slab/it's.woff2"), 'woff2')
    writeRepo(FONTS_YAML.replace('museo-slab/museo-500.woff2', "\"museo-slab/it's.woff2\""))

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      'fonts.yaml fonts.museo slab[0].file must be a .woff2 file named with letters, digits, - and _.'
    )
  })

  it('throws on a family name with characters outside letters, digits, spaces, - and _', () => {
    writeRepo(FONTS_YAML.replace('Museo Slab:', "\"Museo'}body{\":"))

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      "fonts.yaml font family \"Museo'}body{\" must use only letters, digits, spaces, - and _."
    )
  })

  it('throws when a listed file is outside the fonts directory', () => {
    writeFileSync(join(repo, 'outside.woff2'), 'woff2')
    writeRepo(FONTS_YAML.replace('museo-slab/museo-500.woff2', '../outside.woff2'))

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      'fonts.yaml fonts.museo slab[0].file must be a .woff2 file named with letters, digits, - and _.'
    )
  })

  it('throws when a listed file links outside the fonts directory', () => {
    writeFileSync(join(repo, 'outside.woff2'), 'woff2')
    rmSync(join(fontsDir, 'museo-slab/museo-500.woff2'))
    symlinkSync(join(repo, 'outside.woff2'), join(fontsDir, 'museo-slab/museo-500.woff2'))

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      'names museo-slab/museo-500.woff2, which links outside $EXTERNAL_FONTS_DIR_CO.'
    )
  })

  it('throws on a weight that is not a CSS font-weight number or range', () => {
    writeRepo(FONTS_YAML.replace('weight: 500', 'weight: bold'))

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      "fonts.yaml fonts.museo slab[0].weight must be a weight such as 400, or a range such as '100 900'."
    )
  })

  it('throws on a style other than normal or italic', () => {
    writeRepo(FONTS_YAML.replace('style: normal', 'style: oblique'))

    expect(() => resolveExternalStateFonts('co', envFor())).toThrow(
      'fonts.yaml fonts.museo slab[0].style must be normal or italic.'
    )
  })
})

describe('copyExternalStateFonts', () => {
  let appRoot

  beforeEach(() => {
    appRoot = mkdtempSync(join(tmpdir(), 'sebt-app-'))
  })

  afterEach(() => {
    rmSync(appRoot, { recursive: true, force: true })
  })

  const copied = (file) => join(appRoot, 'public', 'fonts', 'external', 'co', file)

  it('copies each listed file into public/fonts/external/{state}', () => {
    const result = copyExternalStateFonts(appRoot, envFor())

    expect(result).toEqual([{ state: 'co', label: '$EXTERNAL_FONTS_DIR_CO', count: 3 }])
    for (const file of FONT_FILES) {
      expect(readFileSync(copied(file), 'utf8')).toBe(`woff2:${file}`)
    }
  })

  it('copies only listed files', () => {
    writeFileSync(join(fontsDir, 'unlisted.woff2'), 'woff2')

    copyExternalStateFonts(appRoot, envFor())

    expect(existsSync(copied('unlisted.woff2'))).toBe(false)
    expect(existsSync(copied('fonts.yaml'))).toBe(false)
  })

  it('copies a symlinked file as a regular file', () => {
    const target = join(fontsDir, 'museo-slab', 'real.woff2')
    writeFileSync(target, 'real')
    rmSync(join(fontsDir, 'museo-slab/museo-500.woff2'))
    symlinkSync(target, join(fontsDir, 'museo-slab/museo-500.woff2'))

    copyExternalStateFonts(appRoot, envFor())

    expect(lstatSync(copied('museo-slab/museo-500.woff2')).isSymbolicLink()).toBe(false)
    expect(readFileSync(copied('museo-slab/museo-500.woff2'), 'utf8')).toBe('real')
  })

  it('removes fonts left by an earlier copy', () => {
    copyExternalStateFonts(appRoot, envFor())

    expect(copyExternalStateFonts(appRoot, {})).toEqual([])
    expect(existsSync(join(appRoot, 'public', 'fonts', 'external'))).toBe(false)
  })

  it('copies nothing when a configured state is invalid', () => {
    rmSync(join(fontsDir, 'museo-slab/museo-500.woff2'))

    expect(() => copyExternalStateFonts(appRoot, envFor())).toThrow()
    expect(existsSync(join(appRoot, 'public', 'fonts', 'external'))).toBe(false)
  })
})

describe('copy-state-fonts.js', () => {
  let appRoot

  beforeEach(() => {
    appRoot = mkdtempSync(join(tmpdir(), 'sebt-app-'))
  })

  afterEach(() => {
    rmSync(appRoot, { recursive: true, force: true })
  })

  const run = (env) =>
    spawnSync('node', [join(scriptDir, 'copy-state-fonts.js')], {
      cwd: appRoot,
      env: { ...process.env, ...env },
      encoding: 'utf8'
    })

  it('logs the source of each state it copied', () => {
    const result = run(envFor())

    expect(result.status).toBe(0)
    expect(result.stdout).toContain('fonts: co ($EXTERNAL_FONTS_DIR_CO): 3 file(s)')
  })

  it('fails, naming the problem, when a listed file is missing', () => {
    rmSync(join(fontsDir, 'museo-slab/museo-500.woff2'))

    const result = run(envFor())

    expect(result.status).toBe(1)
    expect(result.stderr).toContain('fonts.museo slab[0].file names museo-slab/museo-500.woff2')
  })
})
