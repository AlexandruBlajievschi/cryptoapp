import { expect, test as base } from '@playwright/test'

// Keep the same it() scenario convention as the unit and component suites.
export const it = base.extend<{ checkBrowserErrors: void }>({
  checkBrowserErrors: [
    async ({ page }, runScenario) => {
      const errors: string[] = []
      page.on('pageerror', (error) => errors.push(error.message))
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
