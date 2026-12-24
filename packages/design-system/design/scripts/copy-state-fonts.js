#!/usr/bin/env node
/**
 * Copies each configured state's fonts from its asset repo into <app>/public/fonts/external/
 * (see state-font-source.js). Run from an app directory, before the theme and font generators.
 */
import './load-env.js'
import { copyExternalStateFonts } from './state-font-source.js'

try {
  for (const { state, label, count } of copyExternalStateFonts(process.cwd())) {
    console.log(`   fonts: ${state} (${label}): ${count} file(s) → public/fonts/external/${state}`)
  }
} catch (error) {
  console.error(`❌ ${error.message}`)
  process.exit(1)
}
