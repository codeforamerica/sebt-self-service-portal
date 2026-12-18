#!/usr/bin/env node
/**
 * Tests for generate-locales.js --app, --out-dir, --ts-out, --sections CLI args
 * and per-output-dir regeneration caching.
 * Run: node packages/design-system/content/scripts/generate-locales.test.js
 */
import { strict as assert } from 'assert'
import { execFileSync, spawnSync } from 'child_process'
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'fs'
import { join } from 'path'
import { fileURLToPath } from 'url'

const __dirname = fileURLToPath(new URL('.', import.meta.url))
const script = join(__dirname, 'generate-locales.js')
const tmpDir = join(__dirname, '__test_tmp__')

function setup() {
  rmSync(tmpDir, { recursive: true, force: true })
  mkdirSync(join(tmpDir, 'states'), { recursive: true })
  mkdirSync(join(tmpDir, 'locales'), { recursive: true })
  mkdirSync(join(tmpDir, 'ts-out'), { recursive: true })

  // Minimal fixture CSV with portal-only and shared content
  const csv = [
    'Content,🟢 CO English Current,🟢 CO Español Current',
    'GLOBAL - Button Continue,Continue,Continuar',
    'S1 - Landing Page - Title,Portal Landing,Portal Landing ES',
    'S7 - Portal Dashboard - Heading,Dashboard,Panel',
  ].join('\n')
  writeFileSync(join(tmpDir, 'states', 'co.csv'), csv)
}

// Fixtures only carry co.csv, so default to that state rather than every registered one
function run(args) {
  const statesArgs = args.includes('--states') ? [] : ['--states', 'co']
  execFileSync('node', [script, ...args, ...statesArgs], { stdio: 'inherit' })
}

function tryRun(args) {
  return spawnSync('node', [script, ...args], { encoding: 'utf8' })
}

function teardown() {
  rmSync(tmpDir, { recursive: true, force: true })
}

setup()

// Test: --app portal includes landing and dashboard, generates to --out-dir and --ts-out
run([
  '--csv-dir', join(tmpDir, 'states'),
  '--out-dir', join(tmpDir, 'locales'),
  '--ts-out',  join(tmpDir, 'ts-out', 'portal-resources.ts'),
  '--app',     'portal',
])

const portalContent = readFileSync(join(tmpDir, 'ts-out', 'portal-resources.ts'), 'utf8')
assert.ok(portalContent.includes('landing'),   'portal barrel must include landing namespace')
assert.ok(portalContent.includes('dashboard'), 'portal barrel must include dashboard namespace')
assert.ok(portalContent.includes('common'),    'portal barrel must include common namespace')

// Test: --app enrollment includes common but excludes dashboard
run([
  '--csv-dir', join(tmpDir, 'states'),
  '--out-dir', join(tmpDir, 'locales'),
  '--ts-out',  join(tmpDir, 'ts-out', 'enrollment-resources.ts'),
  '--app',     'enrollment',
])

const enrollmentContent = readFileSync(join(tmpDir, 'ts-out', 'enrollment-resources.ts'), 'utf8')
assert.ok(enrollmentContent.includes('common'),     'enrollment barrel must include common namespace')
assert.ok(!enrollmentContent.includes('dashboard'), 'enrollment barrel must NOT include dashboard namespace')

// Test: locale JSON was written to --out-dir (not to script's own directory)
assert.ok(existsSync(join(tmpDir, 'locales', 'en', 'co', 'landing.json')), 'locale JSON must be written to --out-dir')

// Test: new CSV column headers ("Variable Name/Key", "🟢 CO English Current", "🟢 CO Español Current")
setup()
const csvNewHeaders = [
  'Variable Name/Key,🟢 CO English Current,⚪ SOURCE English,🟢 CO Español Current,⚪ SOURCE Español,Notes',
  'GLOBAL - Button Continue,Continue,,Continuar,,',
  'S1 - Landing Page - Title,New Header Landing,,New Header Landing ES,,',
].join('\n')
writeFileSync(join(tmpDir, 'states', 'co.csv'), csvNewHeaders)

run([
  '--csv-dir', join(tmpDir, 'states'),
  '--out-dir', join(tmpDir, 'locales'),
  '--ts-out',  join(tmpDir, 'ts-out', 'new-header-resources.ts'),
  '--app',     'portal',
])

const newHeaderLanding = JSON.parse(readFileSync(join(tmpDir, 'locales', 'en', 'co', 'landing.json'), 'utf8'))
assert.equal(newHeaderLanding.title, 'New Header Landing', 'must parse content from "Variable Name/Key" column header')

const newHeaderCommon = JSON.parse(readFileSync(join(tmpDir, 'locales', 'es', 'co', 'common.json'), 'utf8'))
assert.equal(newHeaderCommon.buttonContinue, 'Continuar', 'must parse Spanish from state-prefixed Español column')

// Test: S11 error/maintenance page namespaces are classified per app
setup()
const csvS11 = [
  'Content,🟢 CO English Current,🟢 CO Español Current',
  'GLOBAL - Button Continue,Continue,Continuar',
  'S11 - 404 Portal - Title,Portal 404,Portal 404 ES',
  'S11 - Maintenance Portal - Title,Portal Maintenance,Portal Maintenance ES',
  'S11 - 404 Enrollment Checker - Title,Checker 404,Checker 404 ES',
  'S11 - Maintenance Enrollment Checker - Title,Checker Maintenance,Checker Maintenance ES',
].join('\n')
writeFileSync(join(tmpDir, 'states', 'co.csv'), csvS11)

run([
  '--csv-dir', join(tmpDir, 'states'),
  '--out-dir', join(tmpDir, 'locales'),
  '--ts-out',  join(tmpDir, 'ts-out', 's11-portal-resources.ts'),
  '--app',     'portal',
])

const s11Portal = readFileSync(join(tmpDir, 'ts-out', 's11-portal-resources.ts'), 'utf8')
assert.ok(s11Portal.includes('404Portal'),                    'portal barrel must include 404Portal namespace')
assert.ok(s11Portal.includes('maintenancePortal'),            'portal barrel must include maintenancePortal namespace')
assert.ok(!s11Portal.includes('404EnrollmentChecker'),        'portal barrel must NOT include 404EnrollmentChecker namespace')
assert.ok(!s11Portal.includes('maintenanceEnrollmentChecker'),'portal barrel must NOT include maintenanceEnrollmentChecker namespace')

run([
  '--csv-dir', join(tmpDir, 'states'),
  '--out-dir', join(tmpDir, 'locales-s11-enrollment'),
  '--ts-out',  join(tmpDir, 'ts-out', 's11-enrollment-resources.ts'),
  '--app',     'enrollment',
])

const s11Enrollment = readFileSync(join(tmpDir, 'ts-out', 's11-enrollment-resources.ts'), 'utf8')
assert.ok(s11Enrollment.includes('404EnrollmentChecker'),         'enrollment barrel must include 404EnrollmentChecker namespace')
assert.ok(s11Enrollment.includes('maintenanceEnrollmentChecker'), 'enrollment barrel must include maintenanceEnrollmentChecker namespace')
assert.ok(!s11Enrollment.includes('404Portal'),                   'enrollment barrel must NOT include 404Portal namespace')
assert.ok(!s11Enrollment.includes('maintenancePortal'),           'enrollment barrel must NOT include maintenancePortal namespace')

// Test: changing --sections with an unchanged CSV must regenerate (cache keys on CLI args)
setup()
run([
  '--csv-dir',  join(tmpDir, 'states'),
  '--out-dir',  join(tmpDir, 'locales'),
  '--ts-out',   join(tmpDir, 'ts-out', 'sections-s1.ts'),
  '--app',      'portal',
  '--sections', 'S1',
])
assert.ok(existsSync(join(tmpDir, 'locales', 'en', 'co', 'landing.json')),   'S1-only run must emit landing.json')
assert.ok(!existsSync(join(tmpDir, 'locales', 'en', 'co', 'dashboard.json')), 'S1-only run must not emit dashboard.json')

run([
  '--csv-dir',  join(tmpDir, 'states'),
  '--out-dir',  join(tmpDir, 'locales'),
  '--ts-out',   join(tmpDir, 'ts-out', 'sections-s1-s7.ts'),
  '--app',      'portal',
  '--sections', 'S1,S7',
])
assert.ok(
  existsSync(join(tmpDir, 'locales', 'en', 'co', 'dashboard.json')),
  'widening --sections with an unchanged CSV must regenerate and emit dashboard.json'
)

// Test: each --out-dir caches independently (second app is not skipped after the first regenerates)
setup()
const outA = join(tmpDir, 'locales-app-a')
const outB = join(tmpDir, 'locales-app-b')
const appArgs = (outDir, tsOut) => [
  '--csv-dir', join(tmpDir, 'states'),
  '--out-dir', outDir,
  '--ts-out',  join(tmpDir, 'ts-out', tsOut),
  '--app',     'portal',
]
run(appArgs(outA, 'cache-a1.ts'))
run(appArgs(outB, 'cache-b1.ts'))

const csvV2 = [
  'Content,🟢 CO English Current,🟢 CO Español Current',
  'GLOBAL - Button Continue,Continue,Continuar',
  'S1 - Landing Page - Title,Updated Landing,Updated Landing ES',
].join('\n')
writeFileSync(join(tmpDir, 'states', 'co.csv'), csvV2)

run(appArgs(outA, 'cache-a2.ts'))
run(appArgs(outB, 'cache-b2.ts'))

const landingB = JSON.parse(readFileSync(join(outB, 'en', 'co', 'landing.json'), 'utf8'))
assert.equal(
  landingB.title,
  'Updated Landing',
  'second out-dir must pick up the CSV change even though the first out-dir already regenerated'
)

// Shared content base: fixtures write tmpDir/shared.csv beside tmpDir/states
const sharedCsv = [
  'Content,Shared English Current,Shared Español Current',
  'GLOBAL - Button Continue,Shared Continue,Continuar compartido',
  'GLOBAL - Button Back,Shared Back,Atrás compartido',
  'S1 - Landing Page - Title,Shared Title,Título compartido',
  'S1 - Landing Page - Subtitle,Shared Subtitle,Subtítulo compartido',
  'S1 - Landing Page - Only Shared,Only shared,Solo compartido',
  'S1 - Landing Page - Help Text,Shared help,Ayuda compartida',
].join('\n')
const stateOverrideCsv = [
  'Content,🟢 CO English Current,🟢 CO Español Current,🟢 CO Amharic Current',
  'GLOBAL - Button Continue,CO Continue,CO Continuar,CO ቀጥል',
  'S1 - Landing Page - Title,,,',
  'S1 - Landing Page - Subtitle,!N/A!,!N/A!,!N/A!',
  'S1 - landing page - help text,,,',
].join('\n')
const sharedArgs = (states) => [
  '--csv-dir', join(tmpDir, 'states'),
  '--out-dir', join(tmpDir, 'locales'),
  '--ts-out',  join(tmpDir, 'ts-out', 'shared-resources.ts'),
  '--app',     'portal',
  '--states',  states,
]
const readLocale = (lang, state, ns) =>
  JSON.parse(readFileSync(join(tmpDir, 'locales', lang, state, `${ns}.json`), 'utf8'))

setup()
writeFileSync(join(tmpDir, 'shared.csv'), sharedCsv)
writeFileSync(join(tmpDir, 'states', 'co.csv'), stateOverrideCsv)
run(sharedArgs('co,demo'))

// Test: a shared-only key is inherited by a state that has a CSV
assert.equal(readLocale('en', 'co', 'landing').onlyShared, 'Only shared', 'shared-only key must be inherited')
assert.equal(readLocale('es', 'co', 'common').buttonBack, 'Atrás compartido', 'shared-only key must be inherited in Spanish')

// Test: a state row replaces the shared row in every language, including ones shared lacks
assert.equal(readLocale('en', 'co', 'common').buttonContinue, 'CO Continue', 'state row must override shared English')
assert.equal(readLocale('es', 'co', 'common').buttonContinue, 'CO Continuar', 'state row must override shared Spanish')
assert.equal(readLocale('am', 'co', 'common').buttonContinue, 'CO ቀጥል', 'state row must supply Amharic')

// Test: an empty state value wins over the shared value, in every language
assert.equal(readLocale('en', 'co', 'landing').title, '', 'empty state English must win over shared')
assert.equal(readLocale('es', 'co', 'landing').title, '', 'empty state Spanish must win over shared')

// Test: a state row overrides a shared row whose key is spelled differently but parses the same
assert.equal(readLocale('en', 'co', 'landing').helpText, '', 'state row must win over a differently-cased shared key')

// Test: a state !N/A! removes a shared key
assert.ok(!('subtitle' in readLocale('en', 'co', 'landing')), 'state !N/A! must remove the shared key (en)')
assert.ok(!('subtitle' in readLocale('es', 'co', 'landing')), 'state !N/A! must remove the shared key (es)')

// Test: a state with no CSV gets shared content only
assert.deepEqual(
  readLocale('en', 'demo', 'landing'),
  { title: 'Shared Title', subtitle: 'Shared Subtitle', onlyShared: 'Only shared', helpText: 'Shared help' },
  'a state without a CSV must get exactly the shared content'
)
assert.equal(readLocale('en', 'demo', 'common').buttonContinue, 'Shared Continue', 'state without a CSV must not see another state overrides')
assert.ok(!existsSync(join(tmpDir, 'locales', 'am', 'demo')), 'shared content without an Amharic column must emit no Amharic files')

// Test: shared.csv change forces regeneration of an otherwise unchanged state set
writeFileSync(
  join(tmpDir, 'shared.csv'),
  sharedCsv.replace('Only shared,Solo compartido', 'Only shared v2,Solo compartido v2')
)
run(sharedArgs('co,demo'))
assert.equal(readLocale('en', 'demo', 'landing').onlyShared, 'Only shared v2', 'shared.csv change must regenerate')
assert.equal(readLocale('en', 'co', 'landing').onlyShared, 'Only shared v2', 'shared.csv change must reach states with their own CSV')

// Test: a state with neither a CSV nor shared content fails with a clear error
setup()
writeFileSync(join(tmpDir, 'states', 'co.csv'), stateOverrideCsv)
const missing = tryRun(sharedArgs('co,demo'))
assert.notEqual(missing.status, 0, 'a state with no CSV and no shared.csv must fail')
assert.ok(missing.stderr.includes('demo'), 'the error must name the state')

// Test: without shared.csv a state keeps only its own rows (behaviour before shared content existed)
setup()
writeFileSync(join(tmpDir, 'states', 'co.csv'), stateOverrideCsv)
run(sharedArgs('co'))
assert.deepEqual(readLocale('en', 'co', 'landing'), { title: '', helpText: '' }, 'without shared.csv only the state rows apply')

// Test: the FIS info page and the replacement confirmation share the result namespace, so each page's keys are prefixed
setup()
writeFileSync(
  join(tmpDir, 'states', 'co.csv'),
  [
    'Content,🟢 CO English Current,🟢 CO Español Current',
    'S6 - Confirm Request Replacement Card - Action,Order card,Pedir tarjeta',
    'S6 - Request Replacement Card FIS - Action,Go to the dashboard,Ir al panel del portal',
  ].join('\n')
)
run(sharedArgs('co'))
assert.equal(readLocale('en', 'co', 'result').confirmAction, 'Order card', 'the confirmation action must keep its own key')
assert.equal(readLocale('en', 'co', 'result').fisAction, 'Go to the dashboard', 'the FIS page action must keep its own key')

// Test: two rows that resolve to one key with different copy fail validation, naming both rows
setup()
writeFileSync(
  join(tmpDir, 'states', 'co.csv'),
  [
    'Content,🟢 CO English Current,🟢 CO Español Current',
    'S1 - Landing Page - Title,Landing title,Título',
    'S1 - Landing page - Title,Other title,Otro título',
  ].join('\n')
)
const collision = tryRun([...sharedArgs('co'), '--validate'])
assert.notEqual(collision.status, 0, 'a key collision with different copy must fail validation')
assert.ok(collision.stderr.includes('S1 - Landing Page - Title'), 'the error must name the first row')
assert.ok(collision.stderr.includes('S1 - Landing page - Title'), 'the error must name the second row')

// Test: rows that resolve to one key with the same copy are not a collision
setup()
writeFileSync(
  join(tmpDir, 'states', 'co.csv'),
  [
    'Content,🟢 CO English Current,🟢 CO Español Current',
    'S1 - Landing Page - Title,Landing title,Título',
    'S1 - Landing page - Title,Landing title,Título',
  ].join('\n')
)
assert.equal(tryRun([...sharedArgs('co'), '--validate']).status, 0, 'duplicate rows with identical copy must pass validation')

console.log('✅ All generate-locales CLI arg tests passed')
teardown()
