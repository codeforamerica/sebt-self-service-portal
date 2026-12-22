import { expect, test, type Page, type Route } from '@playwright/test'

import { fillAndSubmitAddressForm } from '../fixtures/address-form'
import { setupApiRoutes } from '../fixtures/api-routes'
import { injectAuth } from '../fixtures/auth'
import { makeHouseholdData } from '../fixtures/household-data'
import { forCurrentState, type StateCode } from '../fixtures/state'

const ENTERED_BY_STATE: Record<
  StateCode,
  { street: string; city: string; state: string; zip: string }
> = {
  dc: {
    street: '1234 Martin Luther King Jr Avenue SE',
    city: 'Washington',
    state: 'DC',
    zip: '20020'
  },
  co: { street: '1234 East Martin Luther King Jr Blvd', city: 'Denver', state: 'CO', zip: '80205' },
  demo: {
    street: '1234 East Martin Luther King Jr Blvd',
    city: 'Denver',
    state: 'CO',
    zip: '80205'
  },
  nc: {
    street: '1234 Martin Luther King Jr Boulevard',
    city: 'Raleigh',
    state: 'NC',
    zip: '27610'
  }
}
const ENTERED = forCurrentState(ENTERED_BY_STATE)
const LONG_STREET = ENTERED.street

const SHORTENED_BY_STATE: Record<
  StateCode,
  { streetAddress1: string; streetAddress2: null; city: string; state: string; postalCode: string }
> = {
  dc: {
    streetAddress1: '1234 MLK JR Avenue SE',
    streetAddress2: null,
    city: 'Washington',
    state: 'DC',
    postalCode: '20020'
  },
  co: {
    streetAddress1: '1234 East MLK JR Blvd',
    streetAddress2: null,
    city: 'Denver',
    state: 'CO',
    postalCode: '80205'
  },
  demo: {
    streetAddress1: '1234 East MLK JR Blvd',
    streetAddress2: null,
    city: 'Denver',
    state: 'CO',
    postalCode: '80205'
  },
  nc: {
    streetAddress1: '1234 MLK JR Blvd',
    streetAddress2: null,
    city: 'Raleigh',
    state: 'NC',
    postalCode: '27610'
  }
}
const SHORTENED = forCurrentState(SHORTENED_BY_STATE)

const TOO_LONG = { status: 'invalid', reason: 'too_long', maxStreetAddressLength: 30 }
const ABBREVIATED = {
  status: 'suggestion',
  reason: 'abbreviated',
  suggestedAddress: SHORTENED,
  maxStreetAddressLength: 30
}
const VALID = { status: 'valid' }

async function answerAddressUpdates(
  page: Page,
  answers: Array<Record<string, unknown>>
): Promise<Array<Record<string, unknown>>> {
  const bodies: Array<Record<string, unknown>> = []
  await page.route('**/api/household/address*', (route: Route) => {
    if (route.request().method() !== 'PUT') return route.fallback()
    bodies.push(route.request().postDataJSON() as Record<string, unknown>)
    const answer = answers[Math.min(bodies.length, answers.length) - 1] ?? VALID
    return route.fulfill({
      status: answer.status === 'valid' ? 200 : 422,
      contentType: 'application/json',
      body: JSON.stringify(answer)
    })
  })
  return bodies
}

test.describe('Street length is checked by the API, not the form', () => {
  test.beforeEach(async ({ page }) => {
    await injectAuth(page)
    await setupApiRoutes(page, { householdData: makeHouseholdData() })
  })

  test('a street over 30 characters is sent and accepted when the state has no limit', async ({
    page
  }) => {
    const bodies = await answerAddressUpdates(page, [VALID])

    await page.goto('/profile/address')
    await fillAndSubmitAddressForm(page, ENTERED)

    await page.waitForURL('**/profile/address/replacement-cards')
    expect(bodies).toHaveLength(1)
    expect(bodies[0]).toMatchObject({ streetAddress1: LONG_STREET })
  })

  test('a too_long answer keeps the user on the form with the field error and the banner', async ({
    page
  }) => {
    const bodies = await answerAddressUpdates(page, [TOO_LONG])

    await page.goto('/profile/address')
    await fillAndSubmitAddressForm(page, ENTERED)

    await expect(page.locator('.usa-error-message')).toBeVisible()
    await expect(page.locator('#site-alerts .usa-alert--error')).toBeVisible()
    expect(new URL(page.url()).pathname).toBe('/profile/address')
    expect(bodies).toHaveLength(1)
  })

  test('an over-long entered address stays on the suggestion screen, and the shortened street is saved', async ({
    page
  }) => {
    const bodies = await answerAddressUpdates(page, [ABBREVIATED, TOO_LONG, VALID])

    await page.goto('/profile/address')
    await fillAndSubmitAddressForm(page, ENTERED)
    await page.waitForURL('**/profile/address/suggested-address')

    // USWDS radios visually hide the input; click its label.
    await page.locator('label[for="address-entered"]').click()
    await page.getByRole('button', { name: 'Continue' }).click()

    await expect(page.locator('.usa-alert--error')).toBeVisible()
    expect(new URL(page.url()).pathname).toBe('/profile/address/suggested-address')
    expect(bodies[1]).toMatchObject({ streetAddress1: LONG_STREET, acceptEnteredAddress: true })

    await page.locator('label[for="address-suggested"]').click()
    await page.getByRole('button', { name: 'Continue' }).click()

    await page.waitForURL('**/profile/address/replacement-cards')
    expect(bodies).toHaveLength(3)
    expect(bodies[2]).toMatchObject({
      streetAddress1: SHORTENED.streetAddress1,
      acceptEnteredAddress: true
    })
  })
})
