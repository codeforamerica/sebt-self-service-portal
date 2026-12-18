import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

import { currentState } from './state'

const englishLocalesDir = path.join(
  path.dirname(fileURLToPath(import.meta.url)),
  '../../content/locales/en'
)

/** The English copy the state under test renders for a key, read from its generated locale file. */
export function copyFor(namespace: string, key: string): string {
  const localeFile = path.join(englishLocalesDir, currentState, `${namespace}.json`)
  // eslint-disable-next-line security/detect-non-literal-fs-filename -- built from a validated state code and a test's namespace
  const translations: Record<string, unknown> = JSON.parse(fs.readFileSync(localeFile, 'utf8'))
  // eslint-disable-next-line security/detect-object-injection -- key names a translation the test asserts on
  const copy = translations[key]
  if (typeof copy !== 'string') {
    throw new Error(`No English copy for ${namespace}.${key} in state ${currentState}`)
  }
  return copy
}
