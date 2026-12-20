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
  const refresh = button('Refresh price')
  const before = await refresh.boundingBox()
  expect(before).not.toBeNull()
  expect((await add.boundingBox())?.y).toBe(before?.y)
  await add.click()
  const remove = button('Remove from watchlist')
  await expectReadable(remove)
  await expect(remove.locator('svg.tabler-icon-star-filled')).toBeVisible()
  expect((await remove.boundingBox())?.y).toBe(before?.y)
  expect(await refresh.boundingBox()).toEqual(before)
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
