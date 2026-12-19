import { expect, it } from './support/browserTest'
import { arrangeMarketApi } from './support/marketApi'

it.beforeEach(async ({ page }) => {
  await arrangeMarketApi(page)
})

it('all navigation destinations work and have one active link', async ({
  page,
}) => {
  // Arrange
  await page.goto('/')
  const navigation = page.getByRole('navigation', { name: 'Main navigation' })
  // Act and assert: each destination is a separate visible navigation action.
  for (const destination of [
    'Log in / Register',
    'Dashboard',
    'Learn',
    'Portfolio',
    'Premium',
    'Watchlist',
    'Home',
  ]) {
    await navigation
      .getByRole('link', { name: destination, exact: true })
      .click()
    await expect(navigation.locator('[aria-current="page"]')).toHaveCount(1)
    await expect(
      navigation.getByRole('link', { name: destination, exact: true }),
    ).toHaveAttribute('aria-current', 'page')
  }
})

it('keyboard users can skip navigation and see their focus', async ({
  page,
}) => {
  // Arrange
  await page.goto('/')
  await expect(
    page.getByRole('heading', {
      name: 'Welcome to the Crypto Guide application',
    }),
  ).toBeVisible()
  // Act
  await page.keyboard.press('Tab')
  // Assert
  const skip = page.getByRole('link', { name: 'Skip to content' })
  await expect(skip).toBeFocused()
  await expect(skip).toBeVisible()
  expect(
    await skip.evaluate((element) => getComputedStyle(element).outlineStyle),
  ).not.toBe('none')
  await page.keyboard.press('Enter')
  await expect(page.locator('#main-content')).toBeFocused()
})

it('the page fits the viewport and a narrow table scrolls by keyboard', async ({
  page,
}) => {
  // Arrange
  await page.goto('/dashboard')
  await expect(
    page.getByRole('link', { name: 'Bitcoin', exact: true }),
  ).toBeVisible()
  // Assert
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
  ).toBe(true)
  const tableRegion = page.getByRole('region', { name: 'Market coins table' })
  const needsScrolling = await tableRegion.evaluate(
    (element) => element.scrollWidth > element.clientWidth,
  )
  if (page.viewportSize()!.width === 320) {
    expect(needsScrolling).toBe(true)
    // Act
    await tableRegion.focus()
    await page.keyboard.press('ArrowRight')
    // Assert
    await expect
      .poll(() => tableRegion.evaluate((element) => element.scrollLeft))
      .toBeGreaterThan(0)
  }
  expect(
    await page
      .locator('main footer')
      .evaluate((element) => getComputedStyle(element).textAlign),
  ).toBe('center')
})

it('an unknown page can recover through Home', async ({ page }) => {
  // Arrange
  await page.goto('/unknown-page')
  await expect(
    page.getByRole('heading', { name: '404 - Page Not Found' }),
  ).toBeVisible()
  // Act
  await page.getByRole('link', { name: 'Home', exact: true }).click()
  // Assert
  await expect(
    page.getByRole('heading', {
      name: 'Welcome to the Crypto Guide application',
    }),
  ).toBeVisible()
})
