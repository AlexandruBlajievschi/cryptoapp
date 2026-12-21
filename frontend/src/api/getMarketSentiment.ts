import { getJson } from '../lib/http'
import type { MarketSentiment } from '../types/market'

export async function getMarketSentiment(
  signal?: AbortSignal,
): Promise<MarketSentiment | null> {
  const response = await getJson<{
    data: MarketSentiment | { isAvailable: false }
  }>('/api/market/sentiment', signal)
  const reading = response?.data
  if (reading?.isAvailable === false) return null

  if (
    reading?.isAvailable !== true ||
    !Number.isInteger(reading.score) ||
    reading.score < 0 ||
    reading.score > 100 ||
    typeof reading.classification !== 'string' ||
    !reading.classification.trim() ||
    typeof reading.timestamp !== 'string' ||
    !(Date.parse(reading.timestamp) > 0)
  ) {
    throw new Error('The market API returned an invalid sentiment reading.')
  }
  return reading
}
