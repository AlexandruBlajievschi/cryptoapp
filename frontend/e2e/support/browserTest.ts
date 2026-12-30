import { expect, test as base } from '@playwright/test'

// Keep the same it() scenario convention as the unit and component suites.
export const it = base.extend<{ checkBrowserErrors: void }>({
  checkBrowserErrors: [
    async ({ page }, runScenario) => {
      const errors: string[] = []
      page.on('pageerror', (error) => errors.push(error.message))
      await page.route('**/api/me', (route) => route.fulfill({ status: 401 }))
      await page.route('**/api/billing/entitlements', (route) =>
        route.fulfill({
          json: {
            data: {
              plan: 'Free',
              canManageBilling: false,
              isPremium: false,
              currentPeriodEndUtc: null,
              cancelAtPeriodEnd: false,
            },
          },
        }),
      )
      await runScenario()
      expect(
        errors,
        'The browser should not report an uncaught application error.',
      ).toEqual([])
    },
    { auto: true },
  ],
})

export { expect }
