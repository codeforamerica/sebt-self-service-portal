// Reads a state's images from its asset repo: EXTERNAL_STATE_FILE_{STATE} names its state.yaml,
// whose `assets` section lists files in EXTERNAL_IMAGES_DIR_{STATE}.
import { copyFileSync, existsSync, mkdirSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs'
import { dirname, isAbsolute, join, relative, resolve, sep } from 'node:path'
import { fileURLToPath } from 'node:url'
import { parse } from 'yaml'

const scriptDir = dirname(fileURLToPath(import.meta.url))
const repoRoot = resolve(scriptDir, '../../../..')

const IMAGES_PREFIX = 'EXTERNAL_IMAGES_DIR_'
const STATE_FILE_PREFIX = 'EXTERNAL_STATE_FILE_'
const ICON_NAMES = ['translate', 'faqs', 'contact']
// Mirrors CHECKER_ASSETS in the enrollment checker's src/lib/checkerAssetPath.ts.
const CHECKER_SLOTS = [
  'landingLogo',
  'formCard',
  'reviewCard',
  'resultsEnrolled',
  'resultsNotEnrolled',
  'resultsNotEnrolledClosed',
  'errorCard'
]

/** True when a path relative to a directory leaves it. */
const isOutside = (relativePath) =>
  relativePath === '..' || relativePath.startsWith(`..${sep}`) || isAbsolute(relativePath)

/** Public URL prefix for a state's copied images, relative to each app's public/ directory. */
const publicPrefix = (state) => `/images/external/${state}`

function requirePositiveNumber(value, path) {
  if (typeof value !== 'number' || !(value > 0)) {
    throw new Error(`state.yaml ${path} must be a positive number.`)
  }
  return value
}

function requireString(value, path) {
  if (typeof value !== 'string' || value.trim() === '') {
    throw new Error(`state.yaml ${path} must be a non-empty string.`)
  }
  return value
}

/**
 * @param {string} state lowercase state code, e.g. 'co'
 * @param {Record<string, string|undefined>} env
 * @returns {null | { imagesDir: string, files: string[], assets: object, label: string }} `files` are
 *   relative to `imagesDir`; `assets` holds public paths, sizes and alt text for the apps.
 */
export function resolveExternalStateImages(state, env = process.env) {
  const upper = state.toUpperCase()
  const imagesVar = `${IMAGES_PREFIX}${upper}`
  const stateFileVar = `${STATE_FILE_PREFIX}${upper}`
  const imagesValue = env[imagesVar]
  const stateFileValue = env[stateFileVar]

  if (!imagesValue && !stateFileValue) {
    return null
  }
  if (!imagesValue || !stateFileValue) {
    const [setVar, unsetVar] = imagesValue ? [imagesVar, stateFileVar] : [stateFileVar, imagesVar]
    throw new Error(`${setVar} is set, but ${unsetVar} is not. Set both, or neither.`)
  }

  const imagesDir = resolve(repoRoot, imagesValue)
  const stateFile = resolve(repoRoot, stateFileValue)
  // Never fall back to the in-repo images: they may be stale for a state maintained elsewhere.
  if (!existsSync(stateFile)) {
    throw new Error(`${stateFileVar} is set, but no file was found there: ${stateFile}`)
  }

  const assets = parse(readFileSync(stateFile, 'utf8'))?.assets ?? {}
  const files = new Set()

  function publicPath(file, path) {
    requireString(file, path)
    const full = resolve(imagesDir, file)
    const inside = relative(imagesDir, full)
    if (isOutside(inside)) {
      throw new Error(`state.yaml ${path} names ${file}, which is outside $${imagesVar}.`)
    }
    if (!existsSync(full)) {
      throw new Error(`state.yaml ${path} names ${file}, which was not found in $${imagesVar}: ${full}`)
    }
    // A symlink can point anywhere, so check where it lands too.
    if (isOutside(relative(realpathSync(imagesDir), realpathSync(full)))) {
      throw new Error(`state.yaml ${path} names ${file}, which links outside $${imagesVar}.`)
    }
    const normalized = inside.split('\\').join('/')
    files.add(normalized)
    return `${publicPrefix(state)}/${normalized}`
  }

  function sizedImage(entry, path) {
    if (!entry || typeof entry !== 'object') {
      throw new Error(`state.yaml ${path} is required, with file, width and height.`)
    }
    return {
      src: publicPath(entry.file, path),
      width: requirePositiveNumber(entry.width, `${path}.width`),
      height: requirePositiveNumber(entry.height, `${path}.height`)
    }
  }

  const resolved = { logo: sizedImage(assets.logo, 'assets.logo') }

  if (assets.seal) {
    resolved.seal = {
      ...sizedImage(assets.seal, 'assets.seal'),
      alt: requireString(assets.seal.alt, 'assets.seal.alt')
    }
  }

  if (assets.icons) {
    resolved.icons = Object.fromEntries(
      Object.entries(assets.icons).map(([name, file]) => {
        if (!ICON_NAMES.includes(name)) {
          throw new Error(`state.yaml assets.icons.${name} is not an icon the portal shows: ${ICON_NAMES.join(', ')}.`)
        }
        return [name, publicPath(file, `assets.icons.${name}`)]
      })
    )
  }

  if (assets.checker) {
    resolved.checker = Object.fromEntries(
      Object.entries(assets.checker).map(([slot, file]) => {
        if (!CHECKER_SLOTS.includes(slot)) {
          throw new Error(
            `state.yaml assets.checker.${slot} is not a slot the enrollment checker shows: ${CHECKER_SLOTS.join(', ')}.`
          )
        }
        return [slot, publicPath(file, `assets.checker.${slot}`)]
      })
    )
  }

  return {
    imagesDir,
    files: [...files],
    assets: resolved,
    label: `$${imagesVar}, $${stateFileVar}`
  }
}

/** Lowercase codes of every state with an external images variable set. */
function configuredStates(env) {
  const states = new Set()
  for (const key of Object.keys(env)) {
    for (const prefix of [IMAGES_PREFIX, STATE_FILE_PREFIX]) {
      if (key.startsWith(prefix) && env[key]) {
        states.add(key.slice(prefix.length).toLowerCase())
      }
    }
  }
  return [...states].sort()
}

/** Written beside public/ by each copy, so the app describes exactly the files that were copied. */
const manifestPath = (appRoot) => join(appRoot, '.state-images.json')

/**
 * Replaces appRoot/public/images/external with the files each configured state lists, and
 * records their assets for readCopiedStateAssets.
 * @returns {{ state: string, label: string, count: number }[]}
 */
export function copyExternalStateImages(appRoot, env = process.env) {
  const sources = configuredStates(env).map((state) => [state, resolveExternalStateImages(state, env)])
  const target = join(appRoot, 'public', 'images', 'external')
  rmSync(target, { recursive: true, force: true })
  rmSync(manifestPath(appRoot), { force: true })

  if (sources.length) {
    const assetsByState = Object.fromEntries(sources.map(([state, source]) => [state, source.assets]))
    writeFileSync(manifestPath(appRoot), JSON.stringify(assetsByState))
  }

  return sources.map(([state, source]) => {
    for (const file of source.files) {
      const destination = join(target, state, file)
      mkdirSync(dirname(destination), { recursive: true })
      // copyFileSync follows a symlink and writes its contents, never a link.
      copyFileSync(join(source.imagesDir, file), destination)
    }
    return { state, label: source.label, count: source.files.length }
  })
}

/**
 * The value each app's next.config.ts passes as SEBT_EXTERNAL_STATE_ASSETS: the last copy's
 * assets as JSON keyed by state, or '' when it copied none.
 */
export function readCopiedStateAssets(appRoot) {
  const manifest = manifestPath(appRoot)
  return existsSync(manifest) ? readFileSync(manifest, 'utf8') : ''
}
