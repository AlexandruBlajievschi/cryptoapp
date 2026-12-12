import { getJson } from '../lib/http'
import type {
  MarketCoin,
  MarketCoinsResponse,
} from '../routes/dashboard/-market'

export async function getMarketCoins(
  signal?: AbortSignal,
): Promise<MarketCoin[]> {
  const response = await getJson<MarketCoinsResponse>(
    '/api/market/coins?limit=50',
    signal,
  )
  if (!Array.isArray(response?.data)) {
    throw new Error('The market API returned an unexpected response.')
  }
  return response.data
}
