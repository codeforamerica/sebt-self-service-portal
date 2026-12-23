// Locates a state's design token file: design/states/ (where Tokens Studio syncs), unless
// EXTERNAL_TOKENS_DIR_{STATE} points at a directory in the state's own asset repo. A state with
// neither uses design/shared.json, the state-agnostic default theme, whole.
// State styles resolve the same way: design/sass/states/, unless EXTERNAL_STYLES_DIR_{STATE} is set.
import { existsSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const scriptDir = dirname(fileURLToPath(import.meta.url))
const designSystemRoot = resolve(scriptDir, '../..')
const repoRoot = resolve(designSystemRoot, '../..')

/**
 * @param {string} state lowercase state code, e.g. 'co'
 * @param {Record<string, string|undefined>} env
 * @returns {{ path: string, label: string, external: boolean }} `label` names the
 *   source for generated-file headers without exposing a machine-specific path.
 */
export function resolveStateTokens(state, env = process.env) {
  const envVar = `EXTERNAL_TOKENS_DIR_${state.toUpperCase()}`
  const externalDir = env[envVar]

  if (!externalDir) {
    const statePath = join(designSystemRoot, 'design', 'states', `${state}.json`)
    return existsSync(statePath)
      ? { path: statePath, label: `design/states/${state}.json`, external: false }
      : { path: join(designSystemRoot, 'design', 'shared.json'), label: 'design/shared.json', external: false }
  }

  const path = resolve(repoRoot, externalDir, `${state}.json`)
  // Never fall back to the in-repo copy: it may be stale for a state maintained elsewhere.
  if (!existsSync(path)) {
    throw new Error(`${envVar} is set, but ${state}.json was not found there: ${path}`)
  }
  return { path, label: `$${envVar}/${state}.json`, external: true }
}

/**
 * @param {string} state lowercase state code, e.g. 'co'
 * @param {Record<string, string|undefined>} env
 * @returns {{ path: string, label: string, external: boolean } | null} null when the state
 *   has no styles of its own.
 */
export function resolveStateStyles(state, env = process.env) {
  const envVar = `EXTERNAL_STYLES_DIR_${state.toUpperCase()}`
  const externalDir = env[envVar]
  const fileName = `_${state}.scss`

  if (!externalDir) {
    const statePath = join(designSystemRoot, 'design', 'sass', 'states', fileName)
    return existsSync(statePath)
      ? { path: statePath, label: `design/sass/states/${fileName}`, external: false }
      : null
  }

  const path = resolve(repoRoot, externalDir, fileName)
  // Never fall back to the in-repo copy: it may be stale for a state maintained elsewhere.
  if (!existsSync(path)) {
    throw new Error(`${envVar} is set, but ${fileName} was not found there: ${path}`)
  }
  return { path, label: `$${envVar}/${fileName}`, external: true }
}
