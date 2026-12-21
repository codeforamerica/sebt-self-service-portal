#!/usr/bin/env node
/**
 * Copies each configured state's images from its asset repo into <app>/public/images/external/
 * (see state-image-source.js). Run from an app directory, before next build or next dev.
 */
import './load-env.js'
import { copyExternalStateImages } from './state-image-source.js'

try {
  for (const { state, label, count } of copyExternalStateImages(process.cwd())) {
    console.log(`   images: ${state} (${label}): ${count} file(s) → public/images/external/${state}`)
  }
} catch (error) {
  console.error(`❌ ${error.message}`)
  process.exit(1)
}
