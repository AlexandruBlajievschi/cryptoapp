import { getJson } from '../lib/http'
import type { MarketCoin } from '../types/market'

export async function getMarketCoin(
  id: number,
  signal?: AbortSignal,
): Promise<MarketCoin> {
  const response = await getJson<{ data: MarketCoin }>(
    `/api/market/coins/${id}`,
    signal,
  )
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
  return coin
}
