import { expect, it } from './support/browserTest'
import { arrangeMarketApi } from './support/marketApi'

it.beforeEach(async ({ page }) => {
  await arrangeMarketApi(page)
})

it('shows Checkout confirmation until the subscription is active', async ({
  page,
}) => {
  await page.route('**/api/me', (route) =>
    route.fulfill({
      json: { data: { id: 'alice', email: 'alice@example.test' } },
    }),
  )
  let active = false
  await page.route('**/api/billing/entitlements', (route) =>
    route.fulfill({
      json: {
        data: {
          plan: active ? 'Premium' : 'Free',
          canManageBilling: active,
          isPremium: active,
          currentPeriodEndUtc: active ? '2099-12-24T12:00:00Z' : null,
          cancelAtPeriodEnd: false,
        },
      },
    }),
  )
  await page.goto('/premium?checkout=success')
  const account = page.getByRole('link', { name: 'Account' })
  await expect(account.locator('.tabler-icon-user')).toBeVisible()
  const pending = page.getByRole('status', {
    name: 'Confirming your Premium subscription',
  })
  await expect(pending).toBeInViewport({ ratio: 1 })
  await expect(pending.getByRole('heading')).toBeInViewport({ ratio: 1 })
  await expect(page.getByText('Compare plans')).toHaveCount(0)
  await expect(page.getByText('Upgrade to Premium')).toHaveCount(0)
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true)
  active = true
  await expect(
    page
      .getByRole('article', { name: 'Premium plan' })
      .getByText('Current plan'),
  ).toBeInViewport()
  const heading = page.getByRole('heading', { name: 'Compare plans' })
  await expect(heading).toHaveCSS('text-align', 'center')
  await expect(
    page
      .getByRole('article', { name: 'Premium plan' })
      .getByText(/Stripe Checkout uses test cards only/),
  ).toBeVisible()
  await expect(pending).toHaveCount(0)
  await expect(account.locator('.tabler-icon-crown')).toBeInViewport()
  await expect(account).toHaveAccessibleDescription('Premium')
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true)
  await account.focus()
  await page.keyboard.press('Shift+Tab')
  await page.keyboard.press('Tab')
  await expect(account).toBeFocused()
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL('/account')
  await expect(account.locator('.tabler-icon-crown')).toBeVisible()
})

it('keeps the same crown and plan badge through a delayed session check', async ({
  page,
}) => {
  let planReads = 0
  await page.clock.install()
  let premium = true
  await page.route('**/api/billing/entitlements', (route) => {
    planReads++
    return route.fulfill({
      json: {
        data: {
          plan: premium ? 'Premium' : 'Free',
          canManageBilling: premium,
          isPremium: premium,
          currentPeriodEndUtc: premium ? '2099-12-24T12:00:00Z' : null,
          cancelAtPeriodEnd: false,
        },
      },
    })
  })
  const session = { data: { id: 'alice', email: 'alice@example.test' } }
  await page.route('**/api/me', (route) => route.fulfill({ json: session }))
  await page.goto('/premium')
  const crown = page.locator('.tabler-icon-crown')
  const badge = page
    .getByRole('article', { name: 'Premium plan' })
    .getByText('Current plan')
  await expect(badge).toBeVisible()
  // Retain the original nodes so even a brief unmount fails the check.
  const originals = await Promise.all([
    crown.elementHandle(),
    badge.elementHandle(),
  ])
  let release!: () => void
  const pending = new Promise<void>((resolve) => {
    release = resolve
  })
  await page.route(
    '**/api/me',
    async (route) => {
      await pending
      await route.fulfill({ json: session })
    },
    { times: 1 },
  )
  await page.clock.fastForward(301_000)
  const refresh = page.waitForRequest('**/api/me')
  await page.evaluate(() =>
    document.dispatchEvent(new Event('visibilitychange', { bubbles: true })),
  )
  await refresh
  await expect(crown).toBeVisible()
  await expect(badge).toBeVisible()
  const completed = page.waitForResponse('**/api/me')
  release()
  await completed
  await page.evaluate(() => {
    window.dispatchEvent(new Event('offline'))
    window.dispatchEvent(new Event('online'))
  })
  for (const node of originals) expect(await node.isVisible()).toBe(true)
  await page.getByRole('link', { name: 'Account' }).click()
  await expect(page).toHaveURL('/account')
  await expect(crown).toBeVisible()
  expect(planReads).toBe(1)
  premium = false
  await page.reload()
  await expect(page.locator('.tabler-icon-user')).toBeVisible()
  await expect.poll(() => planReads).toBe(2)
  await expect(crown).toHaveCount(0)
})

it('keeps the plan comparison readable and rechecks access at expiry', async ({
  page,
}) => {
  await page.clock.install()
  await page.route('**/api/me', (route) =>
    route.fulfill({
      json: { data: { id: 'alice', email: 'alice@example.test' } },
    }),
  )
  const end = await page.evaluate(() =>
    new Date(Date.now() + 15_000).toISOString(),
  )
  let active = true
  await page.route('**/api/billing/entitlements', (route) =>
    route.fulfill({
      json: {
        data: {
          plan: active ? 'Premium' : 'Free',
          canManageBilling: active,
          isPremium: active,
          currentPeriodEndUtc: active ? end : null,
          cancelAtPeriodEnd: active,
        },
      },
    }),
  )
  await page.goto('/premium')
  await expect(
    page
      .getByRole('article', { name: 'Premium plan' })
      .getByText('Current plan'),
  ).toBeVisible()
  await expect(page.getByText(/5 watchlists/)).toBeVisible()
  const account = page.getByRole('link', { name: 'Account' })
  await expect(account.locator('.tabler-icon-crown')).toBeVisible()
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true)
  active = false
  await page.clock.fastForward(16_000)
  await expect(account.locator('.tabler-icon-user')).toBeVisible()
  await expect(
    page.getByRole('button', { name: 'Upgrade to Premium' }),
  ).toBeVisible()
  await expect(
    page
      .getByRole('article', { name: 'Premium plan' })
      .getByText('Current plan'),
  ).toHaveCount(0)
})

it('all navigation destinations work and have one active link', async ({
  page,
}) => {
  // Arrange
  await page.route('**/api/learning/lessons', (route) =>
    route.fulfill({ json: { data: [] } }),
  )
  await page.goto('/')
  const burger = page.getByRole('button', { name: 'Open navigation' })
  const drawer = page.getByRole('dialog')
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible()
  const mobile = await burger.isVisible()
  for (const destination of [
    'Dashboard',
    'Learn',
    'Portfolio',
    'Premium',
    'Watchlist',
    'Home',
  ]) {
    if (mobile) await burger.click()
    const link = page.getByRole('link', { name: destination, exact: true })
    await link.click()
    if (mobile) {
      await expect(drawer).toBeHidden()
      await burger.click()
    }
    await expect(link).toHaveAttribute('aria-current', 'page')
    await page.mouse.move(0, 0)
    const colors = await link.evaluate((element) => {
      const { color, backgroundColor } = getComputedStyle(element)
      return { color, backgroundColor }
    })
    expect(colors.color).not.toBe(colors.backgroundColor)
    await expect(
      page
        .getByRole('navigation', { name: 'Main navigation' })
        .locator('[aria-current="page"]'),
    ).toHaveCount(1)
    if (mobile) {
      await page.keyboard.press('Escape')
      await expect(drawer).toBeHidden()
    }
  }
})

it('fills the header and puts Sign in at the right edge on short pages', async ({
  page,
}) => {
  await page.goto('/')
  const signIn = page.getByRole('button', { name: 'Sign in' })
  await expect(signIn).toBeVisible()
  const header = page.getByRole('banner')
  const width = await page.evaluate(() => document.body.clientWidth)
  expect(await header.evaluate((el) => el.getBoundingClientRect().width)).toBe(
    width,
  )
  expect(
    await page.evaluate(
      () => getComputedStyle(document.documentElement).scrollbarGutter,
    ),
  ).toBe('stable')
  const content = await page.getByRole('heading', { level: 1 }).boundingBox()
  const action = await signIn.boundingBox()
  expect(
    Math.abs(action!.x + action!.width - content!.x - content!.width),
  ).toBeLessThan(2)
  expect(await page.evaluate(() => document.body.scrollWidth)).toBe(width)
})

it('keeps the session check and market skeletons visible only until data arrives', async ({
  page,
}) => {
  let release!: () => void
  const pending = new Promise<void>((resolve) => {
    release = resolve
  })
  await page.route(
    (url) => url.pathname.startsWith('/api/'),
    async (route) => {
      await pending
      await route.fallback()
    },
  )
  await page.goto('/dashboard')
  const skeleton = page.getByRole('status', { name: 'Loading market data' })
  await expect(skeleton).toBeVisible()
  const placeholder = skeleton.locator('.mantine-Skeleton-root').first()
  await page.emulateMedia({ reducedMotion: 'reduce' })
  await expect(placeholder).not.toHaveAttribute('data-animate')
  await page.emulateMedia({ reducedMotion: 'no-preference' })
  await expect(placeholder).toHaveAttribute('data-animate')
  await expect(
    page.getByRole('status', { name: 'Checking session' }),
  ).toBeVisible()
  await expect(page.getByRole('button', { name: 'Sign in' })).toHaveCount(0)
  expect(
    await page.evaluate(
      () =>
        document.documentElement.scrollWidth <=
        document.documentElement.clientWidth,
    ),
  ).toBe(true)
  release()
  await expect(page.getByRole('link', { name: 'Bitcoin' })).toBeVisible()
  await expect(skeleton).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible()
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
  const burger = page.getByRole('button', { name: 'Open navigation' })
  if (await burger.isVisible()) await burger.click()
  await page.getByRole('link', { name: 'Home', exact: true }).click()
  // Assert
  await expect(
    page.getByRole('heading', {
      name: 'Welcome to the Crypto Guide application',
    }),
  ).toBeVisible()
})

it('opens a portal and preserves the market view when dismissed', async ({
  page,
}) => {
  await page.goto('/dashboard')
  const search = page.getByRole('textbox', { name: 'Search coins' })
  await search.fill('bit')
  const signIn = page.getByRole('button', { name: 'Sign in' })
  const dialog = page.getByRole('dialog', { name: 'Account access' })
  const before = await signIn.boundingBox()
  await signIn.click()
  await expect(dialog).toBeVisible()
  expect(await dialog.evaluate((el) => !el.closest('#root'))).toBe(true)
  await expect(dialog.getByLabel('Email')).toBeFocused()
  await expect(page).toHaveURL(/dashboard$/)
  const during = await signIn.boundingBox()
  expect(during!.x).toBeCloseTo(before!.x, 0)
  await dialog.getByRole('button', { name: 'Register form' }).click()
  await expect(dialog.getByLabel('Confirm password')).toBeVisible()
  expect((await dialog.boundingBox())!.x).toBeGreaterThan(0)
  expect(await dialog.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(
    true,
  )
  await dialog.getByRole('button', { name: 'Log in form' }).click()
  await expect(dialog.getByLabel('Remember me')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(dialog).toBeHidden()
  await expect(signIn).toBeFocused()
  await signIn.click()
  await dialog.getByRole('button', { name: 'Close account dialog' }).click()
  await expect(dialog).toBeHidden()
  await signIn.click()
  await expect(dialog).toBeVisible()
  await page.mouse.click(3, 3)
  await expect(dialog).toBeHidden()
  await expect(search).toHaveValue('bit')
  await expect(page.getByRole('link', { name: 'Bitcoin' })).toBeVisible()
})
