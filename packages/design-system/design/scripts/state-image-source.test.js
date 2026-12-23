import { spawnSync } from 'node:child_process'
import {
  existsSync,
  lstatSync,
  mkdirSync,
  mkdtempSync,
  readFileSync,
  rmSync,
  symlinkSync,
  writeFileSync
} from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, relative, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'

import {
  copyExternalStateImages,
  readCopiedStateAssets,
  resolveExternalStateImages
} from './state-image-source.js'

const scriptDir = dirname(fileURLToPath(import.meta.url))
const repoRoot = resolve(scriptDir, '../../../..')

const STATE_YAML = `code: co
assets:
  logo:
    file: logo.svg
    width: 192
    height: 28
  seal:
    file: seal.svg
    width: 136
    height: 28
    alt: Colorado Official State Web Portal
  icons:
    translate: icons/translate.svg
  checker:
    landingLogo: checker/landing-logo.svg
    formCard: checker/icon-form-card.svg
`

let repo

function writeRepo(stateYaml = STATE_YAML) {
  writeFileSync(join(repo, 'state.yaml'), stateYaml)
  for (const file of [
    'logo.svg',
    'seal.svg',
    'icons/translate.svg',
    'checker/landing-logo.svg',
    'checker/icon-form-card.svg'
  ]) {
    mkdirSync(dirname(join(repo, 'images', file)), { recursive: true })
    writeFileSync(join(repo, 'images', file), `<svg data-file="${file}"/>`)
  }
}

function envFor(dir = repo) {
  return { EXTERNAL_IMAGES_DIR_CO: join(dir, 'images'), EXTERNAL_STATE_FILE_CO: join(dir, 'state.yaml') }
}

beforeEach(() => {
  repo = mkdtempSync(join(tmpdir(), 'sebt-state-images-'))
  writeRepo()
})

afterEach(() => {
  rmSync(repo, { recursive: true, force: true })
})

describe('resolveExternalStateImages', () => {
  it('returns null when neither variable is set', () => {
    expect(resolveExternalStateImages('co', {})).toBeNull()
  })

  it('maps each asset to a public path under images/external/{state}', () => {
    expect(resolveExternalStateImages('co', envFor()).assets).toEqual({
      logo: { src: '/images/external/co/logo.svg', width: 192, height: 28 },
      seal: {
        src: '/images/external/co/seal.svg',
        width: 136,
        height: 28,
        alt: 'Colorado Official State Web Portal'
      },
      icons: { translate: '/images/external/co/icons/translate.svg' },
      checker: {
        landingLogo: '/images/external/co/checker/landing-logo.svg',
        formCard: '/images/external/co/checker/icon-form-card.svg'
      }
    })
  })

  it('lists each referenced file once', () => {
    writeRepo(`${STATE_YAML}    reviewCard: checker/icon-form-card.svg\n`)

    expect(resolveExternalStateImages('co', envFor()).files.sort()).toEqual([
      'checker/icon-form-card.svg',
      'checker/landing-logo.svg',
      'icons/translate.svg',
      'logo.svg',
      'seal.svg'
    ])
  })

  it('leaves out the optional sections a state omits', () => {
    writeRepo('assets:\n  logo:\n    file: logo.svg\n    width: 287\n    height: 33\n')

    expect(resolveExternalStateImages('co', envFor()).assets).toEqual({
      logo: { src: '/images/external/co/logo.svg', width: 287, height: 33 }
    })
  })

  it('names its sources without exposing a machine path', () => {
    expect(resolveExternalStateImages('co', envFor()).label).toBe(
      '$EXTERNAL_IMAGES_DIR_CO, $EXTERNAL_STATE_FILE_CO'
    )
  })

  it('resolves relative paths against the repository root', () => {
    const env = {
      EXTERNAL_IMAGES_DIR_CO: relative(repoRoot, join(repo, 'images')),
      EXTERNAL_STATE_FILE_CO: relative(repoRoot, join(repo, 'state.yaml'))
    }

    expect(resolveExternalStateImages('co', env).imagesDir).toBe(join(repo, 'images'))
  })

  it('only applies a state variables to that state', () => {
    expect(resolveExternalStateImages('dc', envFor())).toBeNull()
  })

  it('throws when only one of the two variables is set', () => {
    expect(() =>
      resolveExternalStateImages('co', { EXTERNAL_IMAGES_DIR_CO: join(repo, 'images') })
    ).toThrow(/EXTERNAL_IMAGES_DIR_CO is set, but EXTERNAL_STATE_FILE_CO is not/)
  })

  it('throws when the state file is missing', () => {
    rmSync(join(repo, 'state.yaml'))

    expect(() => resolveExternalStateImages('co', envFor())).toThrow(
      /EXTERNAL_STATE_FILE_CO is set, but no file was found there/
    )
  })

  it('throws when the logo is missing from state.yaml', () => {
    writeRepo('assets:\n  icons:\n    translate: icons/translate.svg\n')

    expect(() => resolveExternalStateImages('co', envFor())).toThrow(/assets\.logo/)
  })

  it('throws when a size is not a positive number', () => {
    writeRepo('assets:\n  logo:\n    file: logo.svg\n    width: wide\n    height: 33\n')

    expect(() => resolveExternalStateImages('co', envFor())).toThrow(/assets\.logo\.width/)
  })

  it('throws when the seal has no alt text', () => {
    writeRepo(
      'assets:\n  logo:\n    file: logo.svg\n    width: 1\n    height: 1\n  seal:\n    file: seal.svg\n    width: 1\n    height: 1\n'
    )

    expect(() => resolveExternalStateImages('co', envFor())).toThrow(/assets\.seal\.alt/)
  })

  it('throws for an icon the portal does not have', () => {
    writeRepo(`${STATE_YAML.replace('  checker:', '    search: icons/translate.svg\n  checker:')}`)

    expect(() => resolveExternalStateImages('co', envFor())).toThrow(/assets\.icons\.search/)
  })

  it('throws, naming the asset, when a listed file does not exist', () => {
    rmSync(join(repo, 'images', 'seal.svg'))

    expect(() => resolveExternalStateImages('co', envFor())).toThrow(
      /assets\.seal names seal\.svg, which was not found in \$EXTERNAL_IMAGES_DIR_CO/
    )
  })

  it('refuses a file outside the images directory', () => {
    writeRepo(STATE_YAML.replace('file: logo.svg', 'file: ../state.yaml'))

    expect(() => resolveExternalStateImages('co', envFor())).toThrow(/assets\.logo.*outside/)
  })

  it('refuses a symlink that points outside the images directory', () => {
    rmSync(join(repo, 'images', 'logo.svg'))
    symlinkSync(join(repo, 'state.yaml'), join(repo, 'images', 'logo.svg'))

    expect(() => resolveExternalStateImages('co', envFor())).toThrow(/assets\.logo.*outside/)
  })

  it('accepts a file whose name starts with two dots', () => {
    writeFileSync(join(repo, 'images', '..logo.svg'), '<svg/>')
    writeRepo(STATE_YAML.replace('file: logo.svg', 'file: ..logo.svg'))

    expect(resolveExternalStateImages('co', envFor()).assets.logo.src).toBe('/images/external/co/..logo.svg')
  })

  it('throws for a checker slot the enrollment checker does not have', () => {
    writeRepo(STATE_YAML.replace('formCard:', 'formcard:'))

    expect(() => resolveExternalStateImages('co', envFor())).toThrow(/assets\.checker\.formcard/)
  })
})

describe('copyExternalStateImages', () => {
  let appRoot

  beforeEach(() => {
    appRoot = mkdtempSync(join(tmpdir(), 'sebt-app-'))
  })

  afterEach(() => {
    rmSync(appRoot, { recursive: true, force: true })
  })

  it('copies every referenced file into public/images/external/{state}', () => {
    copyExternalStateImages(appRoot, envFor())

    const target = join(appRoot, 'public', 'images', 'external', 'co')
    expect(readFileSync(join(target, 'checker', 'icon-form-card.svg'), 'utf8')).toBe(
      '<svg data-file="checker/icon-form-card.svg"/>'
    )
    expect(existsSync(join(target, 'logo.svg'))).toBe(true)
  })

  it('copies a symlinked image as a file, not a link', () => {
    rmSync(join(repo, 'images', 'checker', 'icon-form-card.svg'))
    symlinkSync('../logo.svg', join(repo, 'images', 'checker', 'icon-form-card.svg'))

    copyExternalStateImages(appRoot, envFor())

    const copied = join(appRoot, 'public', 'images', 'external', 'co', 'checker', 'icon-form-card.svg')
    expect(lstatSync(copied).isSymbolicLink()).toBe(false)
    expect(readFileSync(copied, 'utf8')).toBe('<svg data-file="logo.svg"/>')
  })

  it('removes images left from an earlier build', () => {
    const stale = join(appRoot, 'public', 'images', 'external', 'dc', 'logo.svg')
    mkdirSync(dirname(stale), { recursive: true })
    writeFileSync(stale, '<svg/>')

    copyExternalStateImages(appRoot, {})

    expect(existsSync(join(appRoot, 'public', 'images', 'external'))).toBe(false)
  })

  it('reports what it copied for each state', () => {
    expect(copyExternalStateImages(appRoot, envFor())).toEqual([
      { state: 'co', label: '$EXTERNAL_IMAGES_DIR_CO, $EXTERNAL_STATE_FILE_CO', count: 5 }
    ])
  })
})

describe('readCopiedStateAssets', () => {
  let appRoot

  beforeEach(() => {
    appRoot = mkdtempSync(join(tmpdir(), 'sebt-app-'))
  })

  afterEach(() => {
    rmSync(appRoot, { recursive: true, force: true })
  })

  it('is empty when nothing has been copied', () => {
    expect(readCopiedStateAssets(appRoot)).toBe('')
  })

  it('describes the copied images of every state, keyed by state', () => {
    copyExternalStateImages(appRoot, envFor())

    const parsed = JSON.parse(readCopiedStateAssets(appRoot))

    expect(Object.keys(parsed)).toEqual(['co'])
    expect(parsed.co.logo.src).toBe('/images/external/co/logo.svg')
    expect(parsed.co.seal.alt).toBe('Colorado Official State Web Portal')
  })

  it('is empty again after a copy with no external images', () => {
    copyExternalStateImages(appRoot, envFor())
    copyExternalStateImages(appRoot, {})

    expect(readCopiedStateAssets(appRoot)).toBe('')
  })

  // Next and the prebuild scripts load different .env.local files, so the app must not re-read the variables.
  it('ignores the environment, describing only what was copied', () => {
    const previous = { ...process.env }
    Object.assign(process.env, envFor())
    try {
      expect(readCopiedStateAssets(appRoot)).toBe('')
    } finally {
      process.env = previous
    }
  })
})

describe('copy-state-images.js', () => {
  let appRoot

  beforeEach(() => {
    appRoot = mkdtempSync(join(tmpdir(), 'sebt-app-'))
  })

  afterEach(() => {
    rmSync(appRoot, { recursive: true, force: true })
  })

  const run = (env) =>
    spawnSync('node', [join(scriptDir, 'copy-state-images.js')], {
      cwd: appRoot,
      env: { ...process.env, ...env },
      encoding: 'utf8'
    })

  it('logs the source of each state it copied', () => {
    const result = run(envFor())

    expect(result.status).toBe(0)
    expect(result.stdout).toContain('images: co ($EXTERNAL_IMAGES_DIR_CO, $EXTERNAL_STATE_FILE_CO)')
  })

  it('fails, naming the problem, when a listed file is missing', () => {
    rmSync(join(repo, 'images', 'logo.svg'))

    const result = run(envFor())

    expect(result.status).toBe(1)
    expect(result.stderr).toContain('assets.logo names logo.svg')
  })
})
