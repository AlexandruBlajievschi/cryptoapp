import {
  bitcoin,
  marketSentiment,
  unavailableSentiment,
} from '../tests/support/coins'
import { expect, it } from './support/browserTest'
import { arrangeMarketApi } from './support/marketApi'
import { arrangeOutagePortfolio } from './support/outagePortfolio'

it.beforeEach(async ({ page }) => {
  await arrangeMarketApi(page)
})

it('shows retained prices and restores trading after recovery', async ({
  page,
}) => {
  await page.route('**/api/me', (route) =>
    route.fulfill({ json: { data: { id: 'A' } } }),
  )
  await page.route('**/api/watchlists', (route) =>
    route.fulfill({
      json: {
        data: [
          {
            id: 7,
            name: 'My Watchlist',
            isDefault: true,
            coinIds: [1, 2],
            coinLimit: 10,
          },
        ],
      },
    }),
  )
  const stale = { headers: { 'X-Cache': 'STALE', 'X-Cache-Expires-In': '0' } }
  await page.route('**/api/market/coins?limit=50&allowStale=true', (route) =>
    route.fulfill({ ...stale, json: { data: [bitcoin] } }),
  )
  let recovered = false
  await arrangeOutagePortfolio(page, () => (recovered ? 61000 : null))
  await page.route('**/api/market/coins/1?allowStale=true', (route) =>
    recovered
      ? route.fulfill({
          headers: { 'X-Cache': 'MISS' },
          json: {
            data: {
              ...bitcoin,
              priceUsd: 61000,
              lastUpdatedUtc: '2026-12-12T10:15:00Z',
            },
          },
        })
      : route.fulfill({ ...stale, json: { data: bitcoin } }),
  )

  await page.goto('/dashboard')
  await expect(page.getByText('Prices may be outdated')).toBeVisible()
  await expect(page.getByText('12 Dec 2026, 10:00 UTC')).toBeVisible()
  await page.goto('/portfolio')
  await expect(page.getByText('Some prices are unavailable')).toBeVisible()
  await expect(
    page.getByRole('table', { name: 'Transaction history' }),
  ).toContainText('BUY')
  await page.goto('/watchlist')
  const rows = page.getByRole('listitem')
  await expect(rows.filter({ hasText: 'Bitcoin' })).toContainText('Stale price')
  await expect(rows.filter({ hasText: 'Litecoin' })).toBeVisible()
  await expect(page.getByText('Stale price')).toHaveCount(1)
  await page.getByRole('link', { name: 'Bitcoin' }).click()
  const buy = page.getByRole('button', { name: 'Buy Bitcoin' })
  const sell = page.getByRole('button', { name: 'Sell Bitcoin' })
  const warning = page.getByText('This price is outdated')
  await expect(warning).toBeVisible()
  await expect(buy).toBeDisabled()
  await expect(sell).toBeDisabled()
  await expect(page.getByText('12 Dec 2026, 10:00 UTC')).toBeVisible()
  recovered = true
  await page.getByRole('button', { name: 'Try again' }).click()
  await expect(warning).toHaveCount(0)
  await expect(page.getByText('$61,000.00')).toBeVisible()
  await expect(page.getByText('12 Dec 2026, 10:15 UTC')).toBeVisible()
  await expect(buy).toBeEnabled()
  await expect(sell).toBeEnabled()
  await page.goto('/portfolio')
  await expect(page.getByText('$122,000.00', { exact: true })).toHaveCount(2)
  await expect(page.getByText('Some prices are unavailable')).toHaveCount(0)
})

it('shows sentiment, attribution and a readable scale when prices fail', async ({
  page,
}) => {
  await page.route('**/api/market/coins?limit=50&allowStale=true', (route) =>
    route.fulfill({ status: 503 }),
  )
  await page.goto('/dashboard')
  const card = page.getByRole('region', { name: 'Fear & Greed Index' })
  await expect(page.getByText('Market data is unavailable')).toBeVisible()
  await expect(card.getByRole('meter')).toHaveAttribute(
    'aria-valuenow',
    String(marketSentiment.score),
  )
  await expect(card.getByText(marketSentiment.classification)).toBeVisible()
  await expect(
    card.getByRole('link', { name: 'Source: Alternative.me' }),
  ).toBeVisible()
  await expect(card.locator('time')).toHaveText('21 Dec 2026, 00:00 UTC')
  expect(
    await card.evaluate(
      (element) => element.scrollWidth <= element.clientWidth,
    ),
  ).toBe(true)
})

it('recovers missing sentiment without interrupting the market table', async ({
  page,
}) => {
  await page.route('**/api/market/sentiment', (route) =>
    route.fulfill({ json: { data: unavailableSentiment } }),
  )
  await page.goto('/dashboard')
  await expect(
    page.getByText(/Market sentiment is temporarily unavailable/),
  ).toBeVisible()
  await expect(page.getByRole('link', { name: 'Bitcoin' })).toBeVisible()
  await page.unroute('**/api/market/sentiment')
  await page.getByRole('button', { name: 'Retry sentiment' }).click()
  await expect(page.getByRole('meter')).toHaveAttribute(
    'aria-valuenow',
    String(marketSentiment.score),
  )
  await expect(page.getByRole('link', { name: 'Bitcoin' })).toBeVisible()
})

it('a dashboard row opens the correct coin and returns to the market', async ({
  page,
}) => {
  // Arrange
  await page.goto('/dashboard')
  const coin = page.getByRole('link', { name: 'Litecoin', exact: true })
  await expect(coin).toBeVisible()
  // Act
  await page
    .getByRole('row')
    .filter({ has: coin })
    .getByRole('cell')
    .first()
    .click()
  // Assert
  await expect(page).toHaveURL(/\/coins\/2$/)
  await expect(
    page.getByRole('heading', { name: 'Litecoin', exact: true }),
  ).toBeVisible()
  const listing = page.waitForRequest(
    '**/api/market/coins?limit=50&allowStale=true',
  )
  await page.getByRole('link', { name: 'Back to market' }).click()
  await listing
  await expect(
    page.getByRole('link', { name: 'Bitcoin', exact: true }),
  ).toBeVisible()
})

it('a direct coin URL survives a browser reload', async ({ page }) => {
  // Arrange
  await page.goto('/coins/1')
  await expect(
    page.getByRole('heading', { name: 'Bitcoin', exact: true }),
  ).toBeVisible()
  // Act
  await page.reload()
  // Assert
  await expect(
    page.getByRole('heading', { name: 'Bitcoin', exact: true }),
  ).toBeVisible()
  await expect(
    page.getByRole('link', { name: 'CoinMarketCap', exact: true }),
  ).toHaveCount(1)
})

it('a missing coin offers a working route back', async ({ page }) => {
  // Arrange
  await page.goto('/coins/99999999')
  await expect(
    page.getByRole('heading', { name: 'Coin not found' }),
  ).toBeVisible()
  // Act
  await page.getByRole('link', { name: 'Back to market' }).click()
  // Assert
  await expect(
    page.getByRole('heading', { name: 'Market snapshot' }),
  ).toBeVisible()
})

it('keyboard column sorting cycles back to default while keeping search', async ({
  page,
}) => {
  // Arrange
  await page.goto('/dashboard')
  await page.getByRole('textbox', { name: 'Search coins' }).fill('coin')
  const names = page.locator('tbody a')
  await page.getByRole('button', { name: 'Name: sort ascending' }).focus()
  // Act and assert: one key press per sort transition
  await page.keyboard.press('Enter')
  await expect(names).toHaveText(['Bitcoin', 'Litecoin'])
  await page.keyboard.press('Space')
  await expect(names).toHaveText(['Litecoin', 'Bitcoin'])
  await page.keyboard.press('Enter')
  await expect(names).toHaveText(['Bitcoin', 'Litecoin'])
  await expect(page.getByRole('textbox', { name: 'Search coins' })).toHaveValue(
    'coin',
  )
})

it('dashboard and coin details keep their source and learning note inside the centered footer', async ({
  page,
}) => {
  // Arrange
  await page.goto('/dashboard')
  await expect(
    page.getByRole('link', { name: 'Bitcoin', exact: true }),
  ).toBeVisible()
  const footer = page.locator('main footer')
  const source = page.getByRole('link', { name: 'CoinMarketCap', exact: true })
  const learningNote = page.getByText(
    'For learning and exploration. No real trades are placed here.',
    { exact: true },
  )

  // Assert the dashboard footer.
  await expect(source).toHaveCount(1)
  await expect(
    footer.getByRole('link', { name: 'CoinMarketCap', exact: true }),
  ).toHaveAttribute('href', 'https://coinmarketcap.com/')
  await expect(footer).toContainText(
    'For learning and exploration. No real trades are placed here.',
  )
  await expect(learningNote).toHaveCount(1)
  expect(
    await footer.evaluate((element) => getComputedStyle(element).textAlign),
  ).toBe('center')

  // Act
  await page.getByRole('link', { name: 'Bitcoin', exact: true }).click()
  await expect(
    page.getByRole('heading', { name: 'Bitcoin', exact: true }),
  ).toBeVisible()

  // Assert the same footer rules on coin details, including narrow-screen layout.
  await expect(source).toHaveCount(1)
  await expect(
    footer.getByRole('link', { name: 'CoinMarketCap', exact: true }),
  ).toHaveCount(1)
  await expect(learningNote).toHaveCount(1)
  await expect(footer).toContainText(
    'For learning and exploration. No real trades are placed here.',
  )
  expect(
    await footer.evaluate((element) => getComputedStyle(element).textAlign),
  ).toBe('center')
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
  ).toBe(true)
})

it('the percentage badge exposes its full value and clicking it does not open the coin', async ({
  page,
}) => {
  // Arrange: make the badge compact enough to need its full-value tooltip.
  await page.route('**/api/market/coins?*', (route) =>
    route.fulfill({ json: { data: [{ ...bitcoin, change24hPercent: 1500 }] } }),
  )
  await page.goto('/dashboard')
  const percentageBadge = page.locator('tbody [tabindex="0"]').first()
  await expect(percentageBadge).toContainText('+1.5k%')

  // Act
  await percentageBadge.focus()

  // Assert
  await expect(page.getByRole('tooltip')).toContainText('+1,500.00%')
  await percentageBadge.click()
  await expect(page).toHaveURL(/\/dashboard$/)
  await expect(
    page.getByRole('link', { name: 'Bitcoin', exact: true }),
  ).toBeVisible()
})

it('appends ten rows on scroll and searches and sorts all 50 coins locally', async ({
  page,
}) => {
  // Arrange
  const coins = Array.from({ length: 50 }, (_, index) => ({
    ...bitcoin,
    id: index + 1,
    rank: index + 1,
    name: 'Coin ' + (index + 1),
    priceUsd: 50 - index,
  }))
  let requests = 0
  await page.route('**/api/market/coins?limit=50&allowStale=true', (route) => {
    requests++
    return route.fulfill({ json: { data: coins } })
  })
  await page.goto('/dashboard')
  const rows = page.locator('tbody a')
  await expect(rows).toHaveCount(10)
  // StrictMode can restart the initial fetch in development.
  const initialRequests = requests

  // Act
  const search = page.getByRole('textbox', { name: 'Search coins' })
  await search.fill('Coin 48')
  await expect(rows).toHaveText(['Coin 48'])
  await search.clear()
  await page
    .getByRole('button', { name: 'Price (USD): sort ascending' })
    .click()
  await expect(rows.first()).toHaveText('Coin 50')
  await expect(rows).toHaveCount(10)
  for (const size of [20, 30, 40, 50]) {
    await page.evaluate(() =>
      window.scrollTo(0, document.documentElement.scrollHeight),
    )
    await expect(rows).toHaveCount(size)
  }

  // Assert
  await expect(rows).toHaveText(coins.map((coin) => coin.name).reverse())
  await expect(
    page.getByRole('button', { name: 'Show more coins' }),
  ).toHaveCount(0)
  expect(requests).toBe(initialRequests)
  await expect(
    page.getByRole('button', { name: 'Refresh prices' }),
  ).toHaveCount(0)
  await expect(rows).toHaveCount(50)
  await rows.last().click()
  await expect(page).toHaveURL(/\/coins\/1$/)
})
