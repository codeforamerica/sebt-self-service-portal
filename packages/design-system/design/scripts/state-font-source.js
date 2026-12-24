// Reads a state's own fonts from its asset repo: EXTERNAL_FONTS_DIR_{STATE} names a directory
// whose fonts.yaml maps each font family to the woff2 files in it.
import { copyFileSync, existsSync, mkdirSync, readFileSync, realpathSync, rmSync } from 'node:fs'
import { dirname, isAbsolute, join, relative, resolve, sep } from 'node:path'
import { fileURLToPath } from 'node:url'
import { parse } from 'yaml'

const scriptDir = dirname(fileURLToPath(import.meta.url))
const repoRoot = resolve(scriptDir, '../../../..')

const FONTS_PREFIX = 'EXTERNAL_FONTS_DIR_'
const WEIGHT = /^\d{1,4}( \d{1,4})?$/
// Paths and family names are written into generated code and CSS, so they stay plain.
const FONT_FILE = /^[A-Za-z0-9_-]+(\/[A-Za-z0-9_-]+)*\.woff2$/
const FAMILY = /^[A-Za-z0-9 _-]+$/
const STYLES = ['normal', 'italic']

/** True when a path relative to a directory leaves it. */
const isOutside = (relativePath) =>
  relativePath === '..' || relativePath.startsWith(`..${sep}`) || isAbsolute(relativePath)

const isPlainObject = (value) => value !== null && typeof value === 'object' && !Array.isArray(value)

/**
 * @param {string} state lowercase state code, e.g. 'co'
 * @param {Record<string, string|undefined>} env
 * @returns {null | { fontsDir: string, files: string[], fonts: object, label: string }} `fonts` has the
 *   shape of LOCAL_FONTS_MAP, with paths to the copies; `files` are relative to `fontsDir`.
 */
export function resolveExternalStateFonts(state, env = process.env) {
  const fontsVar = `${FONTS_PREFIX}${state.toUpperCase()}`
  if (!env[fontsVar]) {
    return null
  }

  const fontsDir = resolve(repoRoot, env[fontsVar])
  const fontsFile = join(fontsDir, 'fonts.yaml')
  // Never fall back to the portal's fonts: they may be stale for a state maintained elsewhere.
  if (!existsSync(fontsFile)) {
    throw new Error(`${fontsVar} is set, but fonts.yaml was not found there: ${fontsFile}`)
  }

  const families = parse(readFileSync(fontsFile, 'utf8'))?.fonts ?? {}
  if (!isPlainObject(families)) {
    throw new Error('fonts.yaml fonts must map each font family to a list of files.')
  }

  const files = new Set()

  function copiedPath(file, path) {
    if (typeof file !== 'string' || !FONT_FILE.test(file)) {
      throw new Error(`fonts.yaml ${path} must be a .woff2 file named with letters, digits, - and _.`)
    }
    const full = join(fontsDir, file)
    if (!existsSync(full)) {
      throw new Error(`fonts.yaml ${path} names ${file}, which was not found in $${fontsVar}: ${full}`)
    }
    // A symlink can point anywhere, so check where it lands too.
    if (isOutside(relative(realpathSync(fontsDir), realpathSync(full)))) {
      throw new Error(`fonts.yaml ${path} names ${file}, which links outside $${fontsVar}.`)
    }
    files.add(file)
    // Relative to each app's generated design/fonts.ts, like LOCAL_FONTS_MAP's paths.
    return `../public/fonts/external/${state}/${file}`
  }

  function face(entry, path) {
    const weight = String(entry?.weight ?? '')
    if (!WEIGHT.test(weight)) {
      throw new Error(`fonts.yaml ${path}.weight must be a weight such as 400, or a range such as '100 900'.`)
    }
    if (!STYLES.includes(entry.style)) {
      throw new Error(`fonts.yaml ${path}.style must be normal or italic.`)
    }
    return { path: copiedPath(entry.file, `${path}.file`), weight, style: entry.style }
  }

  const fonts = Object.fromEntries(
    Object.entries(families).map(([family, faces]) => {
      if (!FAMILY.test(family)) {
        throw new Error(`fonts.yaml font family "${family}" must use only letters, digits, spaces, - and _.`)
      }
      // Tokens are read lowercased (extractFonts), so families are keyed the same way.
      const name = family.toLowerCase()
      if (!Array.isArray(faces) || faces.length === 0 || !faces.every(isPlainObject)) {
        throw new Error(`fonts.yaml fonts.${name} must be a list of files, each with file, weight and style.`)
      }
      return [name, { src: faces.map((entry, index) => face(entry, `fonts.${name}[${index}]`)) }]
    })
  )

  return { fontsDir, files: [...files], fonts, label: `$${fontsVar}` }
}

/** Lowercase codes of every state with an external fonts variable set. */
function configuredStates(env) {
  return Object.keys(env)
    .filter((key) => key.startsWith(FONTS_PREFIX) && env[key])
    .map((key) => key.slice(FONTS_PREFIX.length).toLowerCase())
    .sort()
}

/**
 * Replaces appRoot/public/fonts/external with the files each configured state lists.
 * @returns {{ state: string, label: string, count: number }[]}
 */
export function copyExternalStateFonts(appRoot, env = process.env) {
  const sources = configuredStates(env).map((state) => [state, resolveExternalStateFonts(state, env)])
  const target = join(appRoot, 'public', 'fonts', 'external')
  rmSync(target, { recursive: true, force: true })

  return sources.map(([state, source]) => {
    for (const file of source.files) {
      const destination = join(target, state, file)
      mkdirSync(dirname(destination), { recursive: true })
      // copyFileSync follows a symlink and writes its contents, never a link.
      copyFileSync(join(source.fontsDir, file), destination)
    }
    return { state, label: source.label, count: source.files.length }
  })
}
