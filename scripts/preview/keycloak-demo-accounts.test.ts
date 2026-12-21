import { strict as assert } from 'node:assert'
import { readFileSync } from 'node:fs'
import { describe, it } from 'node:test'

const read = (path: string) => readFileSync(new URL(`../../${path}`, import.meta.url), 'utf8')

const listMatch = read('docker/keycloak/themes/sebt/login/login.ftl').match(
  /#list \[([^\]]*)\] as demoUser/,
)
const demoAccounts = [...(listMatch?.[1] ?? '').matchAll(/"([^"]+)"/g)].map((match) => match[1])

type RealmUser = { username: string; attributes?: Record<string, string[]> }

describe('demo accounts on the Keycloak sign-in page', () => {
  it('lists at least one account', () => {
    assert.ok(demoAccounts.length > 0)
  })

  for (const realmFile of ['sebt-realm.json', 'sebt-realm.preview.json']) {
    it(`are all ID-verified users in ${realmFile}`, () => {
      const users: RealmUser[] = JSON.parse(read(`docker/keycloak/${realmFile}`)).users
      const verified = new Set(
        users
          .filter((user) => user.attributes?.socureIdVerificationLevel)
          .map((user) => user.username),
      )
      assert.deepEqual(
        demoAccounts.filter((name) => !verified.has(name)),
        [],
      )
    })
  }
})
