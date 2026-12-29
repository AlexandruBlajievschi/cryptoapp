import { getJson, postJson, HttpError } from '../lib/http'
import { antiforgeryHeaders, getCurrentUser } from './auth'

export async function exportTransactions(signal: AbortSignal) {
  const response = await fetch('/api/portfolio/export.csv', {
    headers: { Accept: 'text/csv' },
    signal: AbortSignal.any([signal, AbortSignal.timeout(15_000)]),
  })
  if (!response.ok) throw new HttpError(response.status)
  const type = response.headers.get('Content-Type')?.split(';')[0].trim()
  if (response.status !== 200 || type?.toLowerCase() !== 'text/csv')
    throw new Error('Expected a complete CSV response')

  const file = await response.blob()
  if (!file.size) throw new Error('Empty CSV response')
  return file
}

export type Holding = {
  cmcCoinId: number
  name: string | null
  symbol: string | null
  quantity: number
  averageBuyPriceUsd: number
  currentPriceUsd: number | null
  currentValueUsd: number | null
  unrealizedPnlPercent: number | null
  allocationPercent?: number
  costBasisUsd?: number
  unrealizedPnlUsd?: number
  quoteTimestampUtc: string | null
}

type Portfolio = {
  holdings: Holding[]
  totalValueUsd: number | null
  totalCostBasisUsd?: number
  totalUnrealizedPnlUsd?: number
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

// Keep the decimal text intact until the API binds it to a decimal.
export async function submitTrade(
  userId: string,
  cmcCoinId: number,
  side: Trade['side'],
  quantity: string,
) {
  const headers = await antiforgeryHeaders()
  // An account change in another tab must not redirect a pending trade.
  if ((await getCurrentUser())?.id !== userId) throw new HttpError(401)
  const { data } = await postJson<{ data: Trade }>(
    '/api/portfolio/transactions',
    { cmcCoinId, side, quantity },
    undefined,
    headers,
  )
  if (
    !Number.isInteger(data?.id) ||
    data.cmcCoinId !== cmcCoinId ||
    data.side !== side ||
    !Number.isFinite(data.unitPriceUsd) ||
    !Number.isFinite(data.totalUsd) ||
    !Number.isFinite(data.quantity)
  )
    throw new Error('Missing trade confirmation')
  return data
}

type HistoryPage = { items: Trade[]; page: number; hasNext: boolean }

function validMetric(value: unknown) {
  return value === undefined || Number.isFinite(value)
}

export async function getPortfolio(signal: AbortSignal) {
  const { data } = await getJson<{ data: Portfolio }>('/api/portfolio', signal)
  if (
    !Array.isArray(data?.holdings) ||
    !validMetric(data.totalCostBasisUsd) ||
    !validMetric(data.totalUnrealizedPnlUsd) ||
    !data.holdings.every(
      (h) =>
        Number.isInteger(h?.cmcCoinId) &&
        h.quantity > 0 &&
        h.averageBuyPriceUsd > 0 &&
        validMetric(h.allocationPercent) &&
        validMetric(h.costBasisUsd) &&
        validMetric(h.unrealizedPnlUsd) &&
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
