import { describe, expect, it } from 'vitest'
import { pathMatchesPages } from './pathMatchesPages'

describe('pathMatchesPages', () => {
  it('matches every path when there are no pages', () => {
    expect(pathMatchesPages('/anything', undefined)).toBe(true)
    expect(pathMatchesPages('/anything', [])).toBe(true)
  })

  it('matches a listed path exactly', () => {
    expect(pathMatchesPages('/login', ['/login'])).toBe(true)
    expect(pathMatchesPages('/dashboard', ['/login'])).toBe(false)
  })

  it('does not match sub-paths or look-alike prefixes', () => {
    expect(pathMatchesPages('/login/id-proofing', ['/login'])).toBe(false)
    expect(pathMatchesPages('/login-help', ['/login'])).toBe(false)
  })

  it.each(['/login/', 'login', ' login ', '/login//'])('normalizes the config entry %j', (entry) => {
    expect(pathMatchesPages('/login', [entry])).toBe(true)
  })

  it('normalizes the pathname', () => {
    expect(pathMatchesPages('/login/', ['/login'])).toBe(true)
  })

  it('collapses repeated slashes, even long runs', () => {
    expect(pathMatchesPages(`/login${'/'.repeat(100_000)}help`, ['/login/help'])).toBe(true)
  })

  it('matches "/" only against "/"', () => {
    expect(pathMatchesPages('/', ['/'])).toBe(true)
    expect(pathMatchesPages('/login', ['/'])).toBe(false)
    expect(pathMatchesPages('/', ['/login'])).toBe(false)
  })

  it('matches case-sensitively', () => {
    expect(pathMatchesPages('/Login', ['/login'])).toBe(false)
  })

  it('matches when any entry matches', () => {
    expect(pathMatchesPages('/b', ['/a', '/b'])).toBe(true)
  })
})
