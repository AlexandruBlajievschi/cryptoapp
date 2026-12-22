import { expect, it } from './support/browserTest'
import { arrangeMarketApi } from './support/marketApi'

it('buys from coin details and closes the position from the portfolio', async ({
  page,
}) => {
  await arrangeMarketApi(page)
  let owned = 0
  const trades: object[] = []
  const date = '2026-12-22T12:00:00Z'
  await page.route('**/api/me', (r) =>
    r.fulfill({ json: { data: { id: 'A' } } }),
  )
  await page.route('**/api/watchlists', (r) =>
    r.fulfill({
      json: {
        data: [
          {
            id: 1,
            isDefault: true,
            name: 'My Watchlist',
            coinIds: [],
            coinLimit: 10,
          },
        ],
      },
    }),
  )
  await page.route('**/api/auth/antiforgery', (r) =>
    r.fulfill({
      json: { data: { headerName: 'X-Test', requestToken: 'token' } },
    }),
  )
  await page.route('**/api/portfolio', (r) =>
    r.fulfill({
      json: {
        data: {
          isValuationComplete: true,
          totalValueUsd: owned * 60000,
          holdings: owned
            ? [
                {
                  cmcCoinId: 1,
                  symbol: 'BTC',
                  name: 'Bitcoin',
                  quantity: owned,
                  currentPriceUsd: 60000,
                  currentValueUsd: owned * 60000,
                  averageBuyPriceUsd: 60000,
                  unrealizedPnlPercent: 0,
                  quoteTimestampUtc: date,
                },
              ]
            : [],
        },
      },
    }),
  )
  await page.route('**/api/portfolio/transactions?*', (r) =>
    r.fulfill({ json: { data: { page: 1, hasNext: false, items: trades } } }),
  )
  await page.route('**/api/portfolio/transactions', (r) => {
    const body = r.request().postDataJSON()
    const qty = Number(body.quantity)
    owned += body.side === 'BUY' ? qty : -qty
    const data = {
      ...body,
      id: trades.length + 1,
      coinName: 'Bitcoin',
      coinSymbol: 'BTC',
      quantity: qty,
      unitPriceUsd: 60000,
      totalUsd: qty * 60000,
      occurredAtUtc: date,
    }
    trades.unshift(data)
    return r.fulfill({ status: 201, json: { data } })
  })
  await page.goto('/coins/1')
  await page.getByRole('button', { name: 'Buy Bitcoin' }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog.getByText('$60,000.50')).toBeVisible()
  await dialog.getByRole('textbox').fill('0.5')
  await expect(dialog.getByText('$30,000.25')).toBeVisible()
  expect(await dialog.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(
    true,
  )
  await dialog.getByRole('button', { name: 'Confirm buy' }).click()
  await expect(dialog.getByText('Virtual purchase confirmed')).toBeVisible()
  await dialog.getByRole('link', { name: 'View portfolio' }).click()
  await expect(
    page.getByRole('heading', { name: 'My portfolio' }),
  ).toBeVisible()
  await page.getByRole('button', { name: 'Sell Bitcoin' }).click()
  await dialog.getByRole('textbox').fill('0.5')
  await dialog.getByRole('button', { name: 'Confirm sell' }).click()
  await expect(dialog.getByText('Virtual sale confirmed')).toBeVisible()
  await dialog.getByRole('button', { name: 'Done' }).click()
  await expect(page.getByText(/No open holdings/)).toBeVisible()
  await expect(page.getByText('SELL', { exact: true })).toBeVisible()
  await expect(page.getByText('BUY', { exact: true })).toBeVisible()
  expect(trades).toHaveLength(2)
})
