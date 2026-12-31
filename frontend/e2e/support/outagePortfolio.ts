import type { Page } from '@playwright/test'

export async function arrangeOutagePortfolio(
  page: Page,
  currentPrice: () => number | null,
) {
  const purchase = {
    id: 1,
    side: 'BUY',
    cmcCoinId: 1,
    coinName: 'Bitcoin',
    coinSymbol: 'BTC',
    quantity: 2,
    unitPriceUsd: 2,
    totalUsd: 4,
    occurredAtUtc: '2026-12-12T10:00:00Z',
  }
  await page.route('**/api/portfolio/transactions?*', (route) =>
    route.fulfill({
      json: { data: { page: 1, limit: 10, hasNext: false, items: [purchase] } },
    }),
  )
  await page.route('**/api/portfolio', (route) => {
    const price = currentPrice()
    const value = price === null ? null : purchase.quantity * price
    return route.fulfill({
      json: {
        data: {
          isValuationComplete: price !== null,
          totalValueUsd: value,
          holdings: [
            {
              cmcCoinId: purchase.cmcCoinId,
              name: purchase.coinName,
              symbol: purchase.coinSymbol,
              quantity: purchase.quantity,
              averageBuyPriceUsd: purchase.unitPriceUsd,
              currentPriceUsd: price,
              currentValueUsd: value,
              unrealizedPnlPercent:
                price === null
                  ? null
                  : (price / purchase.unitPriceUsd - 1) * 100,
              quoteTimestampUtc: price === null ? null : '2026-12-12T10:15:00Z',
            },
          ],
        },
      },
    })
  })
}
