import { getJsonWithHeaders } from '../lib/http'
import type { MarketResult, MarketCoin } from '../types/market'

export async function getMarketCoin(
  id: number,
  signal?: AbortSignal,
): Promise<MarketResult<MarketCoin>> {
  const { body: response, headers } = await getJsonWithHeaders<{
    data: MarketCoin
  }>(`/api/market/coins/${id}?allowStale=true`, signal)
  const coin = response?.data
  if (
    !coin ||
    coin.id !== id ||
    typeof coin.name !== 'string' ||
    !coin.name.trim() ||
    typeof coin.symbol !== 'string' ||
    !coin.symbol.trim() ||
    !Number.isInteger(coin.rank) ||
    ![
      coin.priceUsd,
      coin.marketCapUsd,
      coin.volume24hUsd,
      coin.change24hPercent,
    ].every(Number.isFinite) ||
    typeof coin.lastUpdatedUtc !== 'string'
  ) {
    throw new Error('The market API returned an unexpected coin response.')
  }
  return { data: coin, isStale: headers.get('X-Cache') === 'STALE' }
}
