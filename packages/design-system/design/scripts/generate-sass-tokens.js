#!/usr/bin/env node
/**
 * Generate USWDS SASS Theme Variables from Figma Design Tokens
 *
 * Transforms state-specific design tokens into USWDS SASS variables
 * that are used at compile time to theme USWDS components.
 *
 * Usage:
 *   node scripts/generate-sass-tokens.js           # Defaults to DC
 *   STATE=co node scripts/generate-sass-tokens.js  # Colorado state
 *
 * Workflow:
 * 1. Read the state's token file (see state-token-source.js)
 * 2. Extract 'theme' object with USWDS settings
 * 3. Convert to SASS variables ($theme-color-primary: 'mint-cool-60v')
 * 4. Output to design/sass/_uswds-theme-{state}.scss
 *
 * Semantic component tokens (SEMANTIC_COMPONENT_TOKENS) are the exception:
 * USWDS has no settings for them, so they are excluded from the
 * @use "uswds-core" with (...) map (unknown settings fail the Sass compile)
 * and emitted instead as plain variables in _uswds-theme-semantic.scss for
 * component SCSS to consume via color().
 */

import './load-env.js'
import { readFileSync, writeFileSync, existsSync, mkdirSync, renameSync } from 'fs'
import { join, dirname, relative } from 'path'
import { fileURLToPath } from 'url'
import { resolveStateStyles, resolveStateTokens } from './state-token-source.js'

const __filename = fileURLToPath(import.meta.url)
const __dirname = dirname(__filename)
const rootDir = join(__dirname, '..', '..')
const rel = p => relative(rootDir, p)

/**
 * Map Figma token names to USWDS SASS variable names
 * USWDS expects specific variable names like $theme-color-primary
 */
const TOKEN_NAME_MAP = {
  // Color tokens - need 'color-' prefix for USWDS
  'theme-primary-family': 'theme-color-primary-family',
  'theme-primary-lightest': 'theme-color-primary-lightest',
  'theme-primary-lighter': 'theme-color-primary-lighter',
  'theme-primary-light': 'theme-color-primary-light',
  'theme-primary': 'theme-color-primary',
  'theme-primary-vivid': 'theme-color-primary-vivid',
  'theme-primary-dark': 'theme-color-primary-dark',
  'theme-primary-darker': 'theme-color-primary-darker',
  'theme-secondary-family': 'theme-color-secondary-family',
  'theme-secondary-lightest': 'theme-color-secondary-lightest',
  'theme-secondary-lighter': 'theme-color-secondary-lighter',
  'theme-secondary-light': 'theme-color-secondary-light',
  'theme-secondary': 'theme-color-secondary',
  'theme-secondary-vivid': 'theme-color-secondary-vivid',
  'theme-secondary-dark': 'theme-color-secondary-dark',
  'theme-secondary-darker': 'theme-color-secondary-darker',
  'theme-accent-cool-lightest': 'theme-color-accent-cool-lightest',
  'theme-accent-cool-lighter': 'theme-color-accent-cool-lighter',
  'theme-accent-cool-light': 'theme-color-accent-cool-light',
  'theme-accent-cool': 'theme-color-accent-cool',
  'theme-accent-cool-dark': 'theme-color-accent-cool-dark',
  'theme-accent-cool-darker': 'theme-color-accent-cool-darker',
  'theme-accent-warm-lightest': 'theme-color-accent-warm-lightest',
  'theme-accent-warm-lighter': 'theme-color-accent-warm-lighter',
  'theme-accent-warm-light': 'theme-color-accent-warm-light',
  'theme-accent-warm': 'theme-color-accent-warm',
  'theme-accent-warm-dark': 'theme-color-accent-warm-dark',
  'theme-accent-warm-darker': 'theme-color-accent-warm-darker',
  'theme-link-color': 'theme-link-color',
  'theme-focus-color': 'theme-focus-color',
  // Non-color tokens - keep as-is
  'theme-button-border-radius': 'theme-button-border-radius',
  'theme-font-type-sans': 'theme-typeface-sans',
  'theme-font-type-serif': 'theme-typeface-serif',
  'theme-font-role-heading': 'theme-font-role-heading',
  'theme-font-role-alt': 'theme-font-role-alt',
  'theme-global-paragraph-styles': 'theme-global-paragraph-styles',
  'theme-global-link-styles': 'theme-global-link-styles',
  'theme-global-content-styles': 'theme-global-content-styles',
  'theme-style-body-element': 'theme-style-body-element',
  'theme-text-measure-narrow': 'theme-text-measure-narrow',
  'theme-text-measure': 'theme-text-measure',
  'theme-text-measure-wide': 'theme-text-measure-wide'
}

/**
 * Semantic component tokens: state-configurable button colors.
 * Not USWDS settings: routed to _uswds-theme-semantic.scss instead of the
 * uswds-core settings map. A state must define all of these or none
 * (none = buttons not yet token-driven for that state).
 */
export const SEMANTIC_COMPONENT_TOKENS = [
  'theme-button-bg',
  'theme-button-bg-hover',
  'theme-button-bg-active',
  'theme-button-text',
  'theme-button-outline-bg',
  'theme-button-outline-border',
  'theme-button-outline-border-hover',
  'theme-button-outline-border-active',
  'theme-button-outline-text',
  'theme-button-outline-bg-hover',
  'theme-button-outline-bg-active'
]

/**
 * Convert token reference to USWDS token string
 * {mint-cool-60v} -> 'mint-cool-60v'
 * {gold-20v} -> 'gold-20v'
 */
export function toUswdsValue(value, type) {
  if (typeof value !== 'string') return value

  // Handle token references: {mint-cool-5} -> 'mint-cool-5'
  if (value.startsWith('{') && value.endsWith('}')) {
    const tokenName = value.slice(1, -1)
    return `'${tokenName}'`
  }

  // Handle already quoted strings
  if (value.startsWith("'") && value.endsWith("'")) {
    return value
  }

  // Handle booleans
  if (type === 'boolean') {
    return value === 'true' ? 'true' : 'false'
  }

  // Handle unquoted font names - need to quote them
  if (type === 'fontFamilies' && !value.startsWith("'")) {
    return `'${value}'`
  }

  return value
}

/**
 * Convert a semantic token's value to a USWDS color() argument.
 * Values must be token references: {theme-secondary-dark} -> 'secondary-dark',
 * {gold-20v} -> 'gold-20v'. Raw hex would compile into color('#...') and fail
 * deep in the Sass build, so it's rejected here with the token named.
 */
function toSemanticValue(tokenName, value) {
  if (typeof value !== 'string' || !/^\{[a-zA-Z0-9-]+\}$/.test(value)) {
    throw new Error(
      `Semantic token "${tokenName}" must reference another token ` +
        `(e.g. {theme-secondary} or {gold-20v}); got: ${JSON.stringify(value)}`
    )
  }
  const ref = value.slice(1, -1)
  // USWDS color() takes role names without the theme- prefix: 'secondary-dark'
  const uswdsName = ref.startsWith('theme-') ? ref.slice('theme-'.length) : ref
  return `'${uswdsName}'`
}

/**
 * Extract semantic component tokens from a theme object.
 * _buttons.scss consumes every one of these variables, so an incomplete set
 * fails here, naming each missing token, rather than as an undefined-variable
 * error deep in the Sass compile.
 */
export function extractSemanticTokens(themeObj) {
  const defined = name => {
    const t = themeObj[name]
    return t && typeof t === 'object' && '$value' in t
  }
  const present = SEMANTIC_COMPONENT_TOKENS.filter(defined)
  const missing = SEMANTIC_COMPONENT_TOKENS.filter(name => !defined(name))

  if (missing.length > 0) {
    throw new Error(
      `State token file defines ${present.length} of ${SEMANTIC_COMPONENT_TOKENS.length} ` +
        `semantic button tokens; missing: ${missing.join(', ')}`
    )
  }

  const variables = present.map(name => ({
    name: `$${name}`,
    value: toSemanticValue(name, themeObj[name].$value)
  }))
  return { variables, missing }
}

/**
 * Process theme tokens into SASS variable declarations
 */
export function processThemeTokens(themeObj) {
  const variables = []

  for (const [tokenName, tokenData] of Object.entries(themeObj)) {
    if (!tokenData || typeof tokenData !== 'object' || !('$value' in tokenData)) {
      continue
    }

    // Semantic component tokens are not USWDS settings; see extractSemanticTokens
    if (SEMANTIC_COMPONENT_TOKENS.includes(tokenName)) {
      continue
    }

    // Map to USWDS variable name
    const uswdsName = TOKEN_NAME_MAP[tokenName] || tokenName
    const sassVarName = `$${uswdsName}`
    const sassValue = toUswdsValue(tokenData.$value, tokenData.$type)

    variables.push({
      name: sassVarName,
      value: sassValue,
      type: tokenData.$type,
      description: tokenData.$description || ''
    })
  }

  return variables
}

/**
 * Format a single SASS variable declaration
 */
function formatSassVariable({ name, value, description }) {
  const lines = []
  if (description) {
    // Add description as comment, handling multi-line
    const shortDesc = description.split('\n')[0].trim()
    if (shortDesc.length <= 80) {
      lines.push(`// ${shortDesc}`)
    }
  }
  lines.push(`${name}: ${value};`)
  return lines.join('\n')
}

/**
 * Generate legacy SASS variable file content (for backward compatibility)
 */
function generateSassContent(state, variables, sourceLabel) {
  const timestamp = new Date().toISOString()

  // Group variables by category
  const colorVars = variables.filter(v => v.name.includes('color-') || v.name.includes('link-') || v.name.includes('focus-'))
  const fontVars = variables.filter(v => v.name.includes('font-') || v.name.includes('typeface-'))
  const otherVars = variables.filter(v => !colorVars.includes(v) && !fontVars.includes(v))

  return `// ==========================================================================
// USWDS Theme Settings - ${state.toUpperCase()}
// ==========================================================================
//
// Auto-generated from Figma Tokens Studio
// Source: ${sourceLabel}
// Generated: ${timestamp}
//
// DO NOT EDIT DIRECTLY - Regenerated from design tokens during build
// ==========================================================================

// --------------------------------------------------------------------------
// Asset Path Settings (MUST be first)
// --------------------------------------------------------------------------
// Tell USWDS where fonts and images are served from (public directory)
// These are copied from node_modules/@uswds/uswds/dist/ during postinstall
// --------------------------------------------------------------------------

$theme-font-path: '/fonts';
$theme-image-path: '/img';

// --------------------------------------------------------------------------
// Color Theme Settings
// --------------------------------------------------------------------------
// These map to USWDS color tokens and control component colors
// Reference: https://designsystem.digital.gov/documentation/settings/#color-settings
// --------------------------------------------------------------------------

${colorVars.map(formatSassVariable).join('\n')}

// --------------------------------------------------------------------------
// Typography Settings
// --------------------------------------------------------------------------
// Font family, roles, and typeface configuration
// Reference: https://designsystem.digital.gov/documentation/settings/#typography-settings
// --------------------------------------------------------------------------

${fontVars.map(formatSassVariable).join('\n')}

// --------------------------------------------------------------------------
// Component & Layout Settings
// --------------------------------------------------------------------------
// Button styles, text measures, and global style flags
// Reference: https://designsystem.digital.gov/documentation/settings/#component-settings
// --------------------------------------------------------------------------

${otherVars.map(formatSassVariable).join('\n')}
`
}

/**
 * Generate the semantic component token partial.
 * Plain SASS variables (not USWDS settings) holding USWDS color-token names,
 * consumed by component SCSS via @use + color().
 */
export function generateSemanticContent(state, variables, timestamp, sourceLabel) {
  const body =
    variables.length > 0
      ? variables.map(v => `${v.name}: ${v.value};`).join('\n')
      : '// No semantic component tokens defined for this state yet.'

  return `// ==========================================================================
// Semantic Component Tokens - ${state.toUpperCase()}
// ==========================================================================
//
// Auto-generated from Figma Tokens Studio
// Source: ${sourceLabel}
// Generated: ${timestamp}
//
// DO NOT EDIT DIRECTLY - Regenerated from design tokens during build
//
// Values are USWDS color-token names for use with color(), e.g.:
//   @use '../uswds-theme-semantic' as semantic;
//   background-color: color(semantic.$theme-button-bg);
// ==========================================================================

${body}
`
}

/**
 * Generate USWDS settings file using @use ... with () syntax for SASS modules
 * This is required for USWDS 3.x proper theme configuration
 */
export function generateSettingsContent(state, variables, timestamp, sourceLabel) {
  // Build the settings map for @use ... with ()
  const settingsLines = []

  // Always include asset paths first
  settingsLines.push('  // Asset paths - fonts and images in public directory')
  settingsLines.push("  $theme-font-path: '/fonts',")
  settingsLines.push("  $theme-image-path: '/img',")
  settingsLines.push('')

  // Group variables
  const colorVars = variables.filter(v => v.name.includes('color-') || v.name.includes('link-') || v.name.includes('focus-'))
  const fontVars = variables.filter(v => v.name.includes('font-') || v.name.includes('typeface-'))
  const otherVars = variables.filter(v => !colorVars.includes(v) && !fontVars.includes(v))

  // Add color settings
  if (colorVars.length > 0) {
    settingsLines.push('  // Color settings (from Figma tokens)')
    for (const v of colorVars) {
      settingsLines.push(`  ${v.name}: ${v.value},`)
    }
    settingsLines.push('')
  }

  // Add font settings (skip typeface tokens as they need special handling)
  const simpleFontVars = fontVars.filter(v => !v.name.includes('typeface-'))
  if (simpleFontVars.length > 0) {
    settingsLines.push('  // Typography settings')
    for (const v of simpleFontVars) {
      settingsLines.push(`  ${v.name}: ${v.value},`)
    }
    settingsLines.push('')
  }

  // Add component settings
  if (otherVars.length > 0) {
    settingsLines.push('  // Component settings')
    for (const v of otherVars) {
      settingsLines.push(`  ${v.name}: ${v.value},`)
    }
    settingsLines.push('')
  }

  // Alert settings (Figma: 24x24 icon = USWDS spacing unit 3)
  settingsLines.push('  // Alert settings (Figma: 24x24 icon = USWDS spacing unit 3)')
  settingsLines.push('  $theme-alert-icon-size: 3,')
  settingsLines.push('')

  // Suppress USWDS release notes printed on every compile
  settingsLines.push('  // Suppress verbose USWDS compile notifications')
  settingsLines.push('  $theme-show-notifications: false,')
  settingsLines.push('')

  // Add utility settings - ensures utility classes override component styles
  settingsLines.push('  // Utility settings')
  settingsLines.push('  $utilities-use-important: true')

  return `// ==========================================================================
// USWDS Settings Override - ${state.toUpperCase()}
// ==========================================================================
//
// Auto-generated from Figma Tokens Studio
// Source: ${sourceLabel}
// Generated: ${timestamp}
//
// DO NOT EDIT DIRECTLY - Regenerated from design tokens during build
//
// This file configures USWDS core settings using the SASS module system.
// Settings must be configured via @use ... with () syntax for SASS modules.
// ==========================================================================

// Load uswds-core with our custom settings
// This must happen BEFORE any other USWDS module is loaded
@use "uswds-core" with (
${settingsLines.join('\n')}
);

// Re-export uswds-core so other modules can access it
@forward "uswds-core";
`
}

/**
 * Writes through a temp file and a rename, so a Sass compile that reads the file at the
 * same time sees the old content or the new content, never a partial write.
 */
export function writeFileAtomic(path, content) {
  const tempPath = `${path}.${process.pid}.tmp`
  writeFileSync(tempPath, content, 'utf8')
  renameSync(tempPath, path)
}

/**
 * The current state's styles partial (see resolveStateStyles), or an empty one for a state
 * without styles. An external file is inlined, since Turbopack refuses files outside the project.
 * @param {string} state
 * @param {{ path: string, label: string, external: boolean } | null} styles
 */
export function generateStateContent(state, styles) {
  if (!styles) {
    return `// DO NOT EDIT DIRECTLY - ${state.toUpperCase()} has no state-specific styles\n`
  }
  const header = `// DO NOT EDIT DIRECTLY - Regenerated during build\n// Source: ${styles.label}\n`
  // A byte order mark is only valid at the start of a file, and the header precedes the contents.
  return styles.external
    ? header + readFileSync(styles.path, 'utf8').replace(/^\uFEFF/, '')
    : `${header}@forward "states/${state}";\n`
}

/**
 * Main entry point
 */
function main() {
  const state = (process.env.STATE || process.env.NEXT_PUBLIC_STATE || 'dc').toLowerCase()
  const timestamp = new Date().toISOString()

  console.log(`🎨 Generating USWDS SASS variables for ${state.toUpperCase()}...`)

  let source
  let styles
  try {
    source = resolveStateTokens(state)
    styles = resolveStateStyles(state)
  } catch (error) {
    console.error(`❌ ${error.message}`)
    process.exit(1)
  }

  // Paths
  const inputPath = source.path
  // generate-theme-css.js points this at a private copy of the Sass tree.
  const outputDir = process.env.SASS_OUTPUT_DIR || join(rootDir, 'design', 'sass')
  const themeOutputPath = join(outputDir, `_uswds-theme-${state}.scss`)
  const settingsOutputPath = join(outputDir, '_uswds-settings.scss')
  const semanticOutputPath = join(outputDir, '_uswds-theme-semantic.scss')
  const stateOutputPath = join(outputDir, '_uswds-state.scss')

  // Check input exists
  if (!existsSync(inputPath)) {
    console.log(`⚠️  No token file found at: ${rel(inputPath)}`)
    console.log('   Skipping SASS token generation.')
    process.exit(0)
  }

  // Ensure output directory exists
  if (!existsSync(outputDir)) {
    mkdirSync(outputDir, { recursive: true })
  }

  // Read and parse tokens
  console.log(`  Reading: ${rel(inputPath)}`)
  const stateJson = JSON.parse(readFileSync(inputPath, 'utf8'))

  if (!stateJson.theme) {
    console.error(`❌ No "theme" object found in ${state}.json`)
    process.exit(1)
  }

  // Process theme tokens
  const variables = processThemeTokens(stateJson.theme)
  console.log(`✅ Extracted ${variables.length} USWDS theme variables`)

  // Extract semantic component tokens (fails on a partial or malformed set)
  let semantic
  try {
    semantic = extractSemanticTokens(stateJson.theme)
  } catch (error) {
    console.error(`❌ ${error.message}`)
    process.exit(1)
  }

  // Generate and write legacy SASS variables file (for backward compatibility)
  const sassContent = generateSassContent(state, variables, source.label)
  writeFileAtomic(themeOutputPath, sassContent)
  console.log(`✅ Generated: ${rel(themeOutputPath)}`)

  // Generate and write USWDS settings file (for SASS module system)
  const settingsContent = generateSettingsContent(state, variables, timestamp, source.label)
  writeFileAtomic(settingsOutputPath, settingsContent)
  console.log(`✅ Generated: ${rel(settingsOutputPath)}`)

  // Generate and write semantic component token partial
  const semanticContent = generateSemanticContent(state, semantic.variables, timestamp, source.label)
  writeFileAtomic(semanticOutputPath, semanticContent)
  console.log(`✅ Generated: ${rel(semanticOutputPath)} (${semantic.variables.length} semantic tokens)`)

  // Generate and write the per-state styles partial
  writeFileAtomic(stateOutputPath, generateStateContent(state, styles))
  console.log(`✅ Generated: ${rel(stateOutputPath)} (${styles ? styles.label : 'no state styles'})`)

  console.log(`✅ ${state.toUpperCase()} SASS theme files generated successfully!`)
}

// Only auto-run when invoked as a script, not when imported by tests.
if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  main()
}
