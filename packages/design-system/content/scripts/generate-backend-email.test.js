import { spawnSync } from 'child_process'
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'fs'
import { tmpdir } from 'os'
import { dirname, join } from 'path'
import { fileURLToPath } from 'url'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'

const script = join(dirname(fileURLToPath(import.meta.url)), 'generate-backend-email.js')

const HEADER = 'Content,🟢 CO English Current,🟢 CO Español Current'
const SHARED_HEADER = 'Content,Shared English Current,Shared Español Current'
const emailRows = (prefix) => [
  `S8 - OTP Email Message - Sender,${prefix} Program,${prefix} Programa`,
  `S8 - OTP Email Message - Subject,${prefix} Subject,${prefix} Asunto`,
  `S8 - OTP Email Message - Body 1,${prefix} Body 1,${prefix} Cuerpo 1`,
  `S8 - OTP Email Message - Body 3,${prefix} Body 3,${prefix} Cuerpo 3`,
]

const LANGUAGES = ['🟡 DC English Current', '🟡 DC Español Current']
const EMAIL_ROWS = [
  ['S8 - OTP Email Message - Sender', 'DC SUN Bucks', 'DC SUN Bucks'],
  ['S8 - OTP Email Message - Subject', 'Your code', 'Tu código'],
  ['S8 - OTP Email Message - Body 1', 'Use this code', 'Usa este código'],
  ['S8 - OTP Email Message - Body 3', 'It expires soon', 'Vence pronto']
]

let dir

function writeStateCsv(state, rows) {
  writeFileSync(join(dir, 'states', `${state}.csv`), [HEADER, ...rows].join('\n'))
}

function writeSharedCsv(rows) {
  writeFileSync(join(dir, 'shared.csv'), [SHARED_HEADER, ...rows].join('\n'))
}

function run(states) {
  return spawnSync(
    'node',
    [script, '--csv-dir', join(dir, 'states'), '--out-dir', join(dir, 'out'), '--states', states],
    { encoding: 'utf8' }
  )
}

/** Runs the generator on one DC CSV and returns its exit status and the file it wrote, if any. */
function emailContentFrom(header) {
  const statesDir = join(dir, 'states')
  const outDir = join(dir, 'out')
  writeFileSync(join(statesDir, 'dc.csv'), [header, ...EMAIL_ROWS].map((row) => row.join(',')).join('\n'))

  const { status, stderr } = spawnSync(
    'node',
    [script, '--csv-dir', statesDir, '--out-dir', outDir, '--states', 'dc'],
    { encoding: 'utf8' }
  )
  const outPath = join(outDir, 'EmailContent.dc.json')
  return { status, stderr, content: existsSync(outPath) ? JSON.parse(readFileSync(outPath, 'utf8')) : null }
}

const readEmail = (state) => JSON.parse(readFileSync(join(dir, 'out', `EmailContent.${state}.json`), 'utf8'))

beforeEach(() => {
  dir = mkdtempSync(join(tmpdir(), 'backend-email-'))
  mkdirSync(join(dir, 'states'))
})

afterEach(() => {
  rmSync(dir, { recursive: true, force: true })
})

describe('generate-backend-email.js', () => {
  it('writes email content from a state CSV when there is no shared content', () => {
    writeStateCsv('co', emailRows('CO'))

    const result = run('co')

    expect(result.status).toBe(0)
    expect(readEmail('co')).toEqual({
      en: { programName: 'CO Program', subject: 'CO Subject', body1: 'CO Body 1', body3: 'CO Body 3' },
      es: { programName: 'CO Programa', subject: 'CO Asunto', body1: 'CO Cuerpo 1', body3: 'CO Cuerpo 3' },
    })
  })

  it('skips a state whose English cell is !N/A!', () => {
    writeStateCsv('co', ['S8 - OTP Email Message - Subject,!N/A!,!N/A!'])

    run('co')

    expect(existsSync(join(dir, 'out', 'EmailContent.co.json'))).toBe(false)
  })

  it('gives a state with no CSV the shared email content', () => {
    writeSharedCsv(emailRows('Shared'))

    const result = run('demo')

    expect(result.status).toBe(0)
    expect(readEmail('demo').en.subject).toBe('Shared Subject')
  })

  it('lets a state row override shared per key, so a state !N/A! removes the email', () => {
    writeSharedCsv(emailRows('Shared'))
    writeStateCsv('co', ['S8 - OTP Email Message - Subject,!N/A!,!N/A!'])
    writeStateCsv('dc', ['S8 - OTP Email Message - Subject,DC Subject,DC Asunto'])

    run('co,dc')

    expect(existsSync(join(dir, 'out', 'EmailContent.co.json'))).toBe(false)
    expect(readEmail('dc').en).toEqual({
      programName: 'Shared Program',
      subject: 'DC Subject',
      body1: 'Shared Body 1',
      body3: 'Shared Body 3',
    })
  })

  it('fails for a state with neither a CSV nor shared content', () => {
    const result = run('demo')

    expect(result.status).not.toBe(0)
    expect(result.stderr).toContain('demo')
  })
})

describe('backend email content', () => {
  it('writes each language from a CSV with a labelled key column', () => {
    const { status, stderr, content } = emailContentFrom(['Variable Name/Key', ...LANGUAGES])

    expect(status, stderr).toBe(0)
    expect(content).toEqual({
      en: { programName: 'DC SUN Bucks', subject: 'Your code', body1: 'Use this code', body3: 'It expires soon' },
      es: { programName: 'DC SUN Bucks', subject: 'Tu código', body1: 'Usa este código', body3: 'Vence pronto' }
    })
  })

  it('writes the same content when the key column has no header', () => {
    const labelled = emailContentFrom(['Variable Name/Key', ...LANGUAGES])
    expect(labelled.content).not.toBeNull()
    rmSync(join(dir, 'out'), { recursive: true, force: true })

    const { status, stderr, content } = emailContentFrom([' ', ...LANGUAGES])

    expect(status, stderr).toBe(0)
    expect(content).toEqual(labelled.content)
  })
})
