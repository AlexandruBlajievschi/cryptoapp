import { expect, it } from './support/browserTest'
import type { Locator } from '@playwright/test'
import { arrangeMarketApi } from './support/marketApi'

async function expectReadable(control: Locator) {
  await expect(control).toBeVisible()
  const { foreground, background } = await control.evaluate((element) => {
    const label = element.querySelector('span:last-child') ?? element
    return {
      foreground: getComputedStyle(label).color,
      background: getComputedStyle(element).backgroundColor,
    }
  })
  expect(foreground).not.toBe(background)
}

it('signs in on a coin, saves it, reloads the list and removes it', async ({
  page,
}) => {
  await arrangeMarketApi(page)
  let signedIn = false
  let ids: number[] = []
  await page.route('**/api/me', (route) =>
    signedIn
      ? route.fulfill({ json: { data: { id: 'A' } } })
      : route.fulfill({ status: 401 }),
  )
  await page.route('**/api/auth/antiforgery', (route) =>
    route.fulfill({
      json: { data: { headerName: 'X-Test', requestToken: 'token' } },
    }),
  )
  await page.route('**/api/auth/login', (route) => {
    signedIn = true
    return route.fulfill({ status: 204 })
  })
  await page.route('**/api/watchlists', (route) =>
    route.fulfill({
      json: {
        data: [
          {
            id: 42,
            name: 'My Watchlist',
            isDefault: true,
            coinIds: ids,
            coinLimit: 10,
          },
        ],
      },
    }),
  )
  await page.route('**/api/watchlists/42/coins', (route) => {
    expect(route.request().method()).toBe('POST')
    expect(route.request().headers()['x-test']).toBe('token')
    expect(route.request().postDataJSON()).toEqual({ cmcCoinId: 1 })
    ids = [1]
    return route.fulfill({ status: 201, json: { data: { cmcCoinId: 1 } } })
  })
  await page.route('**/api/watchlists/42/coins/1', (route) => {
    expect(route.request().method()).toBe('DELETE')
    expect(route.request().headers()['x-test']).toBe('token')
    ids = []
    return route.fulfill({ status: 204 })
  })
  const button = (name: string) =>
    page.getByRole('button', { name, exact: true })
  const fits = () =>
    page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    )
  await page.goto('/coins/1')
  await button('Sign in to save').click()
  await page.getByLabel('Email').fill('reader@example.test')
  await page.getByLabel(/^Password/).fill('Example42!')
  await button('Log in').click()
  await expect(page.getByRole('dialog')).toBeHidden()
  await expect(page).toHaveURL(/\/coins\/1$/)
  const add = button('Add to watchlist')
  await expectReadable(add)
  await expect(add.locator('svg.tabler-icon-star')).toBeVisible()
  await expect(button('Refresh price')).toHaveCount(0)
  await add.click()
  const remove = button('Remove from watchlist')
  await expectReadable(remove)
  await expect(remove.locator('svg.tabler-icon-star-filled')).toBeVisible()
  expect(await fits()).toBe(true)
  await expect(page.getByRole('link', { name: 'View watchlist' })).toHaveCount(
    0,
  )
  const menu = page.getByRole('button', { name: 'Open navigation' })
  if (await menu.isVisible()) await menu.click()
  await page.getByRole('link', { name: 'Watchlist', exact: true }).click()
  await expect(page.getByText('1 of 10 coins saved')).toBeVisible()
  await page.reload()
  await expect(page.getByText('$60,000.50')).toBeVisible()
  await expectReadable(page.getByText('+2.00% · 24h').locator('..'))
  await expect(page.getByRole('link', { name: 'Bitcoin' })).toHaveAttribute(
    'href',
    '/coins/1',
  )
  expect(await fits()).toBe(true)
  await button('Remove Bitcoin from watchlist').click()
  await expect(page.getByText('Your watchlist is empty')).toBeVisible()
  await expect(
    page.getByRole('link', { name: 'Browse market' }),
  ).toHaveAttribute('href', '/dashboard')
  expect(await fits()).toBe(true)
})

it('saves to a new list independently and keeps the default removable after downgrade', async ({
  page,
}) => {
  await arrangeMarketApi(page)
  let premium = true
  const main = {
    id: 7,
    name: 'My Watchlist',
    isDefault: true,
    coinLimit: 50,
    coinIds: [1],
  }
  const extra = {
    id: 8,
    name: 'Savings',
    isDefault: false,
    coinLimit: 50,
    coinIds: [] as number[],
  }
  let created = false
  await page.route('**/api/me', (r) =>
    r.fulfill({ json: { data: { id: 'A' } } }),
  )
  await page.route('**/api/billing/entitlements', (r) =>
    r.fulfill({
      json: {
        data: {
          plan: premium ? 'Premium' : 'Free',
          canManageBilling: premium,
          isPremium: premium,
          currentPeriodEndUtc: premium ? '2099-01-01T00:00:00Z' : null,
          cancelAtPeriodEnd: false,
        },
      },
    }),
  )
  await page.route('**/api/auth/antiforgery', (r) =>
    r.fulfill({
      json: { data: { headerName: 'X-Test', requestToken: 'token' } },
    }),
  )
  await page.route('**/api/watchlists', (r) => {
    if (r.request().method() === 'POST') {
      expect(r.request().postDataJSON()).toEqual({ name: 'Savings' })
      created = true
      return r.fulfill({ status: 201, json: { data: extra } })
    }
    return r.fulfill({
      json: {
        data:
          premium && created
            ? [main, extra]
            : [{ ...main, coinLimit: premium ? 50 : 10 }],
      },
    })
  })
  await page.route('**/api/watchlists/8/coins', (r) => {
    expect(r.request().postDataJSON()).toEqual({ cmcCoinId: 1 })
    extra.coinIds = [1]
    return r.fulfill({ status: 201, json: { data: { cmcCoinId: 1 } } })
  })
  for (const list of [main, extra]) {
    await page.route('**/api/watchlists/' + list.id + '/coins/1', (r) => {
      expect(r.request().method()).toBe('DELETE')
      list.coinIds = []
      return r.fulfill({ status: 204 })
    })
  }
  const button = (name: string) =>
    page.getByRole('button', { name, exact: true })
  const selector = page.getByRole('combobox', { name: 'Watchlist' })
  await page.goto('/watchlist')
  const browse = page.getByRole('link', { name: 'Browse market' })
  await expect(page.getByText('1 of 50 coins saved')).toBeVisible()
  await expect(browse).toHaveCount(0)
  await expect(
    button('New watchlist').locator('svg.tabler-icon-plus'),
  ).toBeVisible()
  await button('New watchlist').click()
  await page.getByLabel(/Watchlist name/).fill('Savings')
  await button('Create').click()
  await expect(selector).toHaveValue('8')
  await expect(browse).toBeVisible()
  await selector.selectOption('7')
  await page.getByRole('link', { name: 'Bitcoin' }).click()
  // Both routes have a Watchlist selector. Wait for the coin page to render.
  const buy = button('Buy Bitcoin')
  const sell = button('Sell Bitcoin')
  await expect(buy).toBeVisible()
  await expect(sell).toBeVisible()
  await selector.selectOption('8')
  await expect(selector).toHaveValue('8')
  await expect(button('Add to watchlist')).toBeVisible()
  const top = (control: Locator) =>
    control.evaluate((el) => el.getBoundingClientRect().top)
  expect(await top(selector)).toBeCloseTo(await top(buy), 0)
  expect(await top(selector)).toBeCloseTo(await top(sell), 0)
  await button('Add to watchlist').click()
  await expect(button('Remove from watchlist')).toBeVisible()
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true)
  const menu = button('Open navigation')
  if (await menu.isVisible()) await menu.click()
  await page.getByRole('link', { name: 'Watchlist', exact: true }).click()
  await expect(selector).toHaveValue('8')
  await button('Remove Bitcoin from watchlist').click()
  await expect(page.getByText('Your watchlist is empty')).toBeVisible()
  expect(main.coinIds).toEqual([1])
  premium = false
  await page.reload()
  await expect(page.getByText('1 of 10 coins saved')).toBeVisible()
  await expect(selector).toHaveCount(0)
  await button('Remove Bitcoin from watchlist').click()
  await expect(page.getByText('Your watchlist is empty')).toBeVisible()
})
