import { getJson } from '../lib/http'

export type Holding = {
  cmcCoinId: number
  name: string | null
  symbol: string | null
  quantity: number
  averageBuyPriceUsd: number
  currentPriceUsd: number | null
  currentValueUsd: number | null
  unrealizedPnlPercent: number | null
  quoteTimestampUtc: string | null
}

type Portfolio = {
  holdings: Holding[]
  totalValueUsd: number | null
  isValuationComplete: boolean
}

export type Trade = {
  coinName: string | null
  coinSymbol: string | null
  id: number
  cmcCoinId: number
  side: 'BUY' | 'SELL'
  quantity: number
  unitPriceUsd: number
  totalUsd: number
  occurredAtUtc: string
}

type HistoryPage = { items: Trade[]; page: number; hasNext: boolean }

export async function getPortfolio(signal: AbortSignal) {
  const { data } = await getJson<{ data: Portfolio }>('/api/portfolio', signal)
  if (
    !Array.isArray(data?.holdings) ||
    !data.holdings.every(
      (h) =>
        Number.isInteger(h?.cmcCoinId) &&
        h.quantity > 0 &&
        h.averageBuyPriceUsd > 0 &&
        [h.currentPriceUsd, h.currentValueUsd, h.unrealizedPnlPercent].every(
          (v) => v === null || Number.isFinite(v),
        ),
    ) ||
    (data.isValuationComplete
      ? !Number.isFinite(data.totalValueUsd)
      : data.totalValueUsd !== null)
  )
    throw new Error('Invalid portfolio response')
  return data
}

export async function getHistory(page: number, signal: AbortSignal) {
  const { data } = await getJson<{ data: HistoryPage }>(
    '/api/portfolio/transactions?page=' + page + '&limit=10',
    signal,
  )
  if (
    data?.page !== page ||
    typeof data.hasNext !== 'boolean' ||
    !Array.isArray(data.items) ||
    !data.items.every(
      (t) =>
        Number.isInteger(t?.id) &&
        Number.isInteger(t.cmcCoinId) &&
        (t.coinName == null || typeof t.coinName === 'string') &&
        (t.coinSymbol == null || typeof t.coinSymbol === 'string') &&
        (t.side === 'BUY' || t.side === 'SELL') &&
        Number.isFinite(t.quantity) &&
        Number.isFinite(t.unitPriceUsd) &&
        Number.isFinite(t.totalUsd) &&
        Number.isFinite(Date.parse(t.occurredAtUtc)),
    )
  )
    throw new Error('Invalid transaction history')
  return data
}
