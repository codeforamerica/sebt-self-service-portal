import { expect, test } from '@playwright/test'

import { setupApiRoutes } from '../fixtures/api-routes'
import { injectAuth } from '../fixtures/auth'

// The dashboard's level-1 heading is visually hidden until it takes focus.
// Showing it must not move the page: a click that lands mid-shift is lost.
test.describe('Dashboard heading focus', () => {
  test.beforeEach(async ({ page }) => {
    await injectAuth(page)
    await setupApiRoutes(page)
    // Arrive by client-side navigation, the way a visitor does after signing in.
    await page.goto('/profile/address')
    await page.getByRole('button', { name: /^back$/i }).click()
    await page.waitForURL('**/dashboard')
    await expect(page.getByRole('heading', { level: 1 })).toBeFocused()
  })

  test('the focused heading is shown with a focus outline', async ({ page }) => {
    const heading = page.getByRole('heading', { level: 1 })

    await expect(heading).toBeInViewport()
    await expect(heading).not.toHaveCSS('outline-style', 'none')
    const isTopmostAtItsCenter = await heading.evaluate((element) => {
      const box = element.getBoundingClientRect()
      const centerX = box.left + box.width / 2
      const centerY = box.top + box.height / 2
      return document.elementFromPoint(centerX, centerY) === element
    })
    expect(isTopmostAtItsCenter).toBe(true)
  })

  test('the first click after arriving follows the link', async ({ page }) => {
    let logoutRequested = false
    await page.route('**/api/auth/logout*', (route) => {
      logoutRequested = true
      return route.fulfill({ status: 200, contentType: 'text/plain', body: '' })
    })

    await page.getByRole('link', { name: /sign out|log out|logout/i }).click()

    await expect.poll(() => logoutRequested).toBe(true)
  })
})
