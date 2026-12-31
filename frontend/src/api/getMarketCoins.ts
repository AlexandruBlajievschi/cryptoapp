import { getJsonWithHeaders } from '../lib/http'
import type {
  MarketResult,
  MarketCoin,
  MarketCoinsResponse,
} from '../types/market'

export async function getMarketCoins(
  signal?: AbortSignal,
): Promise<MarketResult<MarketCoin[]>> {
  const { body: response, headers } =
    await getJsonWithHeaders<MarketCoinsResponse>(
      '/api/market/coins?limit=50&allowStale=true',
      signal,
    )
  if (!Array.isArray(response?.data)) {
    throw new Error('The market API returned an unexpected response.')
  }
  return { data: response.data, isStale: headers.get('X-Cache') === 'STALE' }
}
