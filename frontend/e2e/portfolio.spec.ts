import { readFile } from 'node:fs/promises'
import type { Page } from '@playwright/test'
import { expect, it } from './support/browserTest'
import { arrangeOutagePortfolio } from './support/outagePortfolio'

it('keeps positions and history visible during a market outage and restores valuations on refresh', async ({
  page,
}) => {
  await page.route('**/api/me', (route) =>
    route.fulfill({ json: { data: { id: 'A', email: 'owner@example.test' } } }),
  )
  let price: number | null = null
  await arrangeOutagePortfolio(page, () => price)
  await page.goto('/portfolio')

  const warning = page.getByText('Some prices are unavailable')
  const total = page.getByText(/Total portfolio value/).locator('..')
  const holdings = page.getByRole('table', { name: 'Holdings' })
  const history = page.getByRole('table', { name: 'Transaction history' })
  const cells = holdings.locator('tbody td')
  const currentPrice = cells.filter({ hasText: /^Current price/ })
  const value = cells.filter({ hasText: /^Value/ })
  const returns = cells.filter({ hasText: /^Unrealised P&L/ })
  await expect(warning).toBeVisible()
  await expect(total).toContainText('Unavailable')
  await expect(holdings).toContainText('Bitcoin')
  await expect(cells.filter({ hasText: /^Quantity/ })).toHaveText(
    /^Quantity\s*2$/,
  )
  await expect(currentPrice).toContainText('Unavailable')
  await expect(cells.filter({ hasText: /^Avg. buy price/ })).toContainText(
    '$2.00',
  )
  await expect(value).toContainText('Unavailable')
  await expect(returns).toContainText('Unavailable')
  await expect(history).toContainText('BUY')
  await expect(history).toContainText('Bitcoin')
  await expect(history).toContainText('$4.00')

  price = 2
  await page.getByRole('button', { name: 'Refresh' }).click()
  await expect(warning).toHaveCount(0)
  await expect(total).toContainText('$4.00')
  await expect(currentPrice).toContainText('$2.00')
  await expect(value).toContainText('$4.00')
  await expect(returns).toContainText('0.00%')
  await expect(history.locator('tbody tr')).toHaveCount(1)
  await expect(history).toContainText('BUY')
  await expect(history).toContainText('$4.00')
})

async function openPortfolio(page: Page) {
  let reads = 0
  let premium = true
  await page.route('**/api/billing/entitlements', (route) =>
    route.fulfill({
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
  const date = '2026-12-22T12:00:00Z'
  await page.route('**/api/me', (route) =>
    route.fulfill({ json: { data: { id: 'A', email: 'owner@example.test' } } }),
  )
  await page.route('**/api/portfolio', (route) => {
    reads++
    return route.fulfill({
      json: {
        data: {
          isValuationComplete: true,
          totalValueUsd: 65400,
          totalCostBasisUsd: 55150,
          totalUnrealizedPnlUsd: 10250,
          holdings: [
            {
              cmcCoinId: 1,
              name: 'Bitcoin',
              symbol: 'BTC',
              quantity: 0.6,
              currentPriceUsd: 105000,
              averageBuyPriceUsd: 87500,
              currentValueUsd: 63000,
              unrealizedPnlPercent: 20,
              costBasisUsd: 52500,
              allocationPercent: 96.330275,
              unrealizedPnlUsd: 10500,
              quoteTimestampUtc: date,
            },
            {
              cmcCoinId: 1027,
              name: 'Ethereum',
              symbol: 'ETH',
              quantity: 1,
              currentPriceUsd: 2250,
              averageBuyPriceUsd: 2500,
              currentValueUsd: 2250,
              unrealizedPnlPercent: -10,
              costBasisUsd: 2500,
              allocationPercent: 3.440367,
              unrealizedPnlUsd: -250,
              quoteTimestampUtc: date,
            },
            {
              cmcCoinId: 2,
              name: 'Litecoin',
              symbol: 'LTC',
              quantity: 1,
              currentPriceUsd: 150,
              averageBuyPriceUsd: 150,
              currentValueUsd: 150,
              unrealizedPnlPercent: 0,
              costBasisUsd: 150,
              allocationPercent: 0.229358,
              unrealizedPnlUsd: 0,
              quoteTimestampUtc: date,
            },
          ],
        },
      },
    })
  })
  await page.route('**/api/portfolio/transactions?*', (route) => {
    const first =
      new URL(route.request().url()).searchParams.get('page') === '1'
    return route.fulfill({
      json: {
        data: {
          page: first ? 1 : 2,
          hasNext: first,
          items: [
            {
              id: first ? 2 : 1,
              side: first ? 'SELL' : 'BUY',
              cmcCoinId: 5426,
              coinName: 'Solana',
              coinSymbol: 'SOL',
              quantity: 1,
              unitPriceUsd: 75,
              totalUsd: 75,
              occurredAtUtc: date,
            },
          ],
        },
      },
    })
  })
  await page.goto('/portfolio')
  return {
    get reads() {
      return reads
    },
    downgrade() {
      premium = false
    },
  }
}

it('downloads the complete history once from page two after recoverable errors', async ({
  page,
}) => {
  const portfolio = await openPortfolio(page)
  await page.getByRole('button', { name: 'Next', exact: true }).click()
  await expect(page.getByText('BUY', { exact: true })).toBeVisible()
  const csv = 'TransactionId,Side\r\n1,BUY\r\n2,SELL\r\n'
  let requests = 0
  let downloads = 0
  page.on('download', () => downloads++)
  let finish!: () => void
  const pending = new Promise<void>((resolve) => {
    finish = resolve
  })
  await page.route('**/api/portfolio/export.csv', async (route) => {
    requests++
    if (requests === 1) return route.fulfill({ status: 503, json: {} })
    if (requests === 2) return route.fulfill({ status: 403, json: {} })
    await pending
    await route.fulfill({ contentType: 'text/csv; charset=utf-8', body: csv })
  })
  const button = page.getByRole('button', { name: 'Export CSV' })
  await button.click()
  await expect(page.getByText(/Could not download/)).toBeVisible()
  const retry = page.getByRole('button', { name: 'Try again' })
  await retry.click()
  await expect(page.getByText(/CSV export requires/)).toBeVisible()
  expect(downloads).toBe(0)
  await retry.dblclick()
  await expect(page.getByRole('button', { name: /Exporting/ })).toBeDisabled()
  const download = page.waitForEvent('download')
  finish()
  const file = await download
  expect(file.suggestedFilename()).toBe('portfolio-transactions.csv')
  expect(await readFile(await file.path(), 'utf8')).toBe(csv)
  expect(requests).toBe(3)
  expect(downloads).toBe(1)
  portfolio.downgrade()
  await page.reload()
  await expect(page.getByText('SELL', { exact: true })).toBeVisible()
  await expect(button).toHaveCount(0)
})

it('shows signed returns and pages closed trades without reloading quotes', async ({
  page,
}) => {
  const portfolio = await openPortfolio(page)
  await expect(
    page.getByText('Virtual portfolio — no real assets or orders'),
  ).toBeVisible()
  for (const value of [
    '$65,400.00',
    '$55,150.00',
    '+$10,250.00',
    'Basis $52,500.00',
    'Allocation 96.33%',
    '+$10,500.00',
    '−$250.00',
    '$0.00',
    '+20.00%',
    '-10.00%',
    '0.00%',
    'SELL',
    'Solana',
    'SOL',
  ]) {
    await expect(page.getByText(value, { exact: true })).toBeVisible()
  }
  const coin = page.getByRole('link', { name: 'Bitcoin' })
  expect(
    await coin.evaluate((el) => el.getBoundingClientRect().width),
  ).toBeGreaterThan(35)
  const badge = page.getByText('SELL', { exact: true })
  const colors = await badge.evaluate((el) => [
    getComputedStyle(el).color,
    getComputedStyle(el.parentElement!).backgroundColor,
  ])
  expect(colors[0]).not.toBe(colors[1])

  await page.getByRole('button', { name: 'Next', exact: true }).click()
  await expect(page.getByText('BUY', { exact: true })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Solana' })).toHaveAttribute(
    'href',
    '/coins/5426',
  )
  await expect(
    page.getByRole('button', { name: 'Next', exact: true }),
  ).toBeDisabled()
  await page.getByRole('button', { name: 'Previous', exact: true }).click()
  await expect(page.getByText('SELL', { exact: true })).toBeVisible()
  expect(portfolio.reads).toBe(1)
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
  ).toBe(true)
  await expect(page.getByRole('button', { name: /Buy/i }).first()).toBeVisible()
  portfolio.downgrade()
  await page.reload()
  await expect(page.getByText('+20.00%', { exact: true })).toBeVisible()
  await expect(page.getByText('$87,500.00', { exact: true })).toBeVisible()
  await expect(page.getByText('Cost basis', { exact: true })).toHaveCount(0)
  await expect(page.getByText(/Allocation/)).toHaveCount(0)
  await expect(page.getByText('−$250.00')).toHaveCount(0)
})
