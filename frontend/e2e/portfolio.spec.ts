import { expect, it } from './support/browserTest'

it('shows signed returns and pages closed trades without reloading quotes', async ({
  page,
}) => {
  let reads = 0
  let premium = true
  await page.route('**/api/billing/entitlements', (route) =>
    route.fulfill({
      json: {
        data: {
          plan: premium ? 'Premium' : 'Free',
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
  expect(reads).toBe(1)
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= innerWidth,
    ),
  ).toBe(true)
  await expect(page.getByRole('button', { name: /Buy/i }).first()).toBeVisible()
  premium = false
  await page.reload()
  await expect(page.getByText('+20.00%', { exact: true })).toBeVisible()
  await expect(page.getByText('$87,500.00', { exact: true })).toBeVisible()
  await expect(page.getByText('Cost basis', { exact: true })).toHaveCount(0)
  await expect(page.getByText(/Allocation/)).toHaveCount(0)
  await expect(page.getByText('−$250.00')).toHaveCount(0)
})
