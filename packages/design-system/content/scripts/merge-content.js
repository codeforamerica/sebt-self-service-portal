// Reads content/shared.csv and content/states/{state}.csv into { key, en, es, am } rows, where a
// language is undefined when its CSV has no column for it, and layers a state's rows over shared.

import { existsSync, readFileSync } from 'fs'
import { basename, dirname, join } from 'path'

import { STATE_CODES } from '../../src/lib/state.ts'

/**
 * Parse CSV content into rows
 * Handles quoted fields with commas and newlines
 */
export function parseCSV(content) {
  const rows = []
  let currentRow = []
  let currentField = ''
  let inQuotes = false

  for (let i = 0; i < content.length; i++) {
    const char = content[i]
    const nextChar = content[i + 1]

    if (inQuotes) {
      if (char === '"' && nextChar === '"') {
        currentField += '"'
        i++
      } else if (char === '"') {
        inQuotes = false
      } else {
        currentField += char
      }
    } else {
      if (char === '"') {
        inQuotes = true
      } else if (char === ',') {
        currentRow.push(currentField.trim())
        currentField = ''
      } else if (char === '\n' || (char === '\r' && nextChar === '\n')) {
        currentRow.push(currentField.trim())
        if (currentRow.some((f) => f)) {
          rows.push(currentRow)
        }
        currentRow = []
        currentField = ''
        if (char === '\r') i++
      } else if (char !== '\r') {
        currentField += char
      }
    }
  }

  if (currentField || currentRow.length > 0) {
    currentRow.push(currentField.trim())
    if (currentRow.some((f) => f)) {
      rows.push(currentRow)
    }
  }

  return rows
}

const STATE_COLUMNS = { plainLanguageColumns: false }
// The SOURCE tab behind shared.csv labels its copy columns plainly ("⚪ SOURCE English").
const SHARED_COLUMNS = { plainLanguageColumns: true }

/**
 * Find the column indices in a CSV header row. A state tab's copy is in its "current" language
 * columns ("🟡 DC English Current", never a working export's "⚪ SOURCE English"); only shared
 * content falls back to plain ones. The key column is "Variable Name/Key", any header containing
 * "content", or an unlabelled first column, as CMS tab downloads leave it.
 */
function detectColumns(headerRow, { plainLanguageColumns }) {
  const find = (needle) => headerRow.findIndex((h) => h.toLowerCase().includes(needle))
  const language = (name) => {
    const current = find(`${name} current`)
    return current === -1 && plainLanguageColumns ? find(name) : current
  }
  const labelledKey = headerRow.findIndex((h) => {
    const lower = h.toLowerCase()
    return lower.includes('content') || lower.includes('variable name')
  })
  return {
    key: labelledKey === -1 && headerRow[0] === '' ? 0 : labelledKey,
    en: language('english'),
    es: language('español'),
    am: language('amharic'),
    status: headerRow.findIndex((h) => h.toLowerCase() === 'status'),
  }
}

/** One line naming the required columns a header row lacks and what it holds, or null when it has both. */
function missingColumns(cols, headerRow, fileName, { plainLanguageColumns }) {
  const suffix = plainLanguageColumns ? '' : ' Current'
  const missing = [
    cols.key === -1 && '"Variable Name/Key"',
    cols.en === -1 && `"English${suffix}"`,
  ].filter(Boolean)
  if (missing.length === 0) return null

  return (
    `${fileName} has no ${missing.join(' or ')} column. ` +
    `Required: "Variable Name/Key" (or a first column with a blank header) and "... English${suffix}". ` +
    `Optional: "... Español${suffix}" and "... Amharic${suffix}". ` +
    `Found: ${headerRow.join(' | ') || '(no header row)'}`
  )
}

/** Normalize parsed CSV rows (header first) into { key, en, es, am } rows. */
export function normalizeRows(csvRows, fileName, columnRules = STATE_COLUMNS) {
  const [headerRow = [], ...dataRows] = csvRows
  const cols = detectColumns(headerRow, columnRules)
  const problem = missingColumns(cols, headerRow, fileName, columnRules)
  if (problem) {
    throw new Error(problem)
  }

  const cell = (row, idx) => (idx === -1 ? undefined : row[idx] || '')
  // A working tab publishes the way the sheet's publish tabs do: Ready rows only, no prototype text.
  const isPublished = (row) =>
    cols.status === -1 ||
    ((row[cols.status] ?? '').toLowerCase().startsWith('ready') && !row[cols.key].startsWith('PROTO -'))

  return dataRows
    .filter((row) => row[cols.key] && row[cols.key].trim())
    .filter(isPublished)
    .map((row) => ({
      key: row[cols.key],
      en: cell(row, cols.en),
      es: cell(row, cols.es),
      am: cell(row, cols.am),
    }))
}

/** Read a CSV file into normalized rows. */
function readContentRows(csvPath, columnRules) {
  return normalizeRows(parseCSV(readFileSync(csvPath, 'utf8')), basename(csvPath), columnRules)
}

/**
 * The header problem of every located content file, so a generator can fail on an unreadable CSV
 * before it deletes any output.
 */
export function contentHeaderProblems({ sharedPath, states }) {
  const files = [
    ...(sharedPath ? [[sharedPath, SHARED_COLUMNS]] : []),
    ...states.filter(({ csvPath }) => csvPath).map(({ csvPath }) => [csvPath, STATE_COLUMNS]),
  ]
  return files
    .map(([csvPath, columnRules]) => {
      const [headerRow = []] = parseCSV(readFileSync(csvPath, 'utf8'))
      return missingColumns(detectColumns(headerRow, columnRules), headerRow, basename(csvPath), columnRules)
    })
    .filter(Boolean)
}

const normalizedKey = (row) => row.key.toLowerCase().replace(/\s+/g, ' ').trim()

/**
 * Merge shared rows with a state's rows. A state row replaces every shared row with the same
 * key, even when its value is blank or the ignore marker; `keyOf` decides when keys match.
 */
export function mergeContentRows(sharedRows, stateRows, keyOf = normalizedKey) {
  const stateKeys = new Set(stateRows.map(keyOf))
  return [...sharedRows.filter((row) => !stateKeys.has(keyOf(row))), ...stateRows]
}

/** shared.csv sits beside the states directory, never inside it. */
export function sharedCsvPathFor(statesDir) {
  return join(dirname(statesDir), 'shared.csv')
}

/** Comma-separated override (for fixtures) or every registered state code. */
export function resolveStates(statesArg) {
  if (!statesArg) return [...STATE_CODES]
  return statesArg.split(',').map((s) => s.trim().toLowerCase()).filter(Boolean)
}

/**
 * Locate the content sources for each state. A state needs its own CSV, shared.csv, or both.
 * Returns { sharedPath: string | null, states: [{ state, csvPath: string | null }] }.
 */
export function locateContent(statesDir, states) {
  const sharedPath = sharedCsvPathFor(statesDir)
  const hasShared = existsSync(sharedPath)

  const located = states.map((state) => {
    const csvPath = join(statesDir, `${state}.csv`)
    const hasCsv = existsSync(csvPath)
    if (!hasCsv && !hasShared) {
      throw new Error(
        `No content for state "${state}": expected ${csvPath} or a shared content file at ${sharedPath}`
      )
    }
    return { state, csvPath: hasCsv ? csvPath : null }
  })

  return { sharedPath: hasShared ? sharedPath : null, states: located }
}

/** Merged normalized rows for one state. */
export function loadStateRows({ csvPath }, sharedPath, keyOf) {
  const sharedRows = sharedPath ? readContentRows(sharedPath, SHARED_COLUMNS) : []
  const stateRows = csvPath ? readContentRows(csvPath, STATE_COLUMNS) : []
  return mergeContentRows(sharedRows, stateRows, keyOf)
}
