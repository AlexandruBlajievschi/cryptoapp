import type { Page } from '@playwright/test'
import {
  bitcoin,
  litecoin,
  marketCoins,
  marketSentiment,
} from '../../tests/support/coins'

// All API traffic is intercepted. Browser tests never depend on the backend/provider.
export async function arrangeMarketApi(page: Page) {
  await page.route(
    (url) => url.pathname.startsWith('/api/market/'),
    async (route) => {
      const headers = { 'X-Cache': 'HIT' }
      const url = new URL(route.request().url())
      if (url.pathname === '/api/market/sentiment') {
        await route.fulfill({ json: { data: marketSentiment } })
      } else if (url.pathname === '/api/market/coins') {
        await route.fulfill({ headers, json: { data: marketCoins } })
      } else if (url.pathname === '/api/market/coins/1') {
        await route.fulfill({ headers, json: { data: bitcoin } })
      } else if (url.pathname === '/api/market/coins/2') {
        await route.fulfill({ headers, json: { data: litecoin } })
      } else {
        await route.fulfill({ status: 404, json: { title: 'Coin not found.' } })
      }
    },
  )
}
