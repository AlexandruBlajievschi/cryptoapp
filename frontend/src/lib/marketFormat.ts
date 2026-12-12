import type { MarketCoin } from '../types/market'

const priceFormat = new Intl.NumberFormat('en-US', {
  style: 'currency',
  currency: 'USD',
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
})
const smallPriceFormat = new Intl.NumberFormat('en-US', {
  style: 'currency',
  currency: 'USD',
  minimumFractionDigits: 2,
  maximumFractionDigits: 8,
})
const marketCapFormat = new Intl.NumberFormat('en-US', {
  style: 'currency',
  currency: 'USD',
  maximumFractionDigits: 0,
})
const changeFormat = new Intl.NumberFormat('en-US', {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
  signDisplay: 'exceptZero',
})
const compactChangeFormat = new Intl.NumberFormat('en-US', {
  notation: 'compact',
  maximumFractionDigits: 1,
  signDisplay: 'exceptZero',
})
const scientificChangeFormat = new Intl.NumberFormat('en-US', {
  notation: 'scientific',
  maximumFractionDigits: 1,
  signDisplay: 'exceptZero',
})
const timestampFormat = new Intl.DateTimeFormat('en-GB', {
  dateStyle: 'medium',
  timeStyle: 'short',
  timeZone: 'UTC',
})

export function formatPriceUsd(value: number): string {
  if (!Number.isFinite(value)) return 'Unavailable'
  if (value > 0 && value < 0.00000001) return '<$0.00000001'
  return value > 0 && value < 1
    ? smallPriceFormat.format(value)
    : priceFormat.format(value)
}

export function formatMarketCapUsd(value: number): string {
  return Number.isFinite(value) ? marketCapFormat.format(value) : 'Unavailable'
}

export function formatFullPercentChange(value: number): string {
  return Number.isFinite(value)
    ? `${changeFormat.format(value)}%`
    : 'Unavailable'
}

export function formatPercentChange(value: number): string {
  if (!Number.isFinite(value)) return 'Unavailable'
  if (Math.abs(value) >= 1e15) return `${scientificChangeFormat.format(value)}%`
  if (Math.abs(value) >= 1000)
    return `${compactChangeFormat.format(value).replace('K', 'k')}%`
  return formatFullPercentChange(value)
}

export function formatUtcTimestamp(value: number): string {
  return Number.isFinite(value) && value > 0
    ? `${timestampFormat.format(value)} UTC`
    : 'Unavailable'
}

export function oldestQuoteTimestamp(coins: MarketCoin[]): number | null {
  if (!coins.length) return null
  const timestamps = coins.map((coin) => Date.parse(coin.lastUpdatedUtc))
  return timestamps.every(
    (timestamp) => Number.isFinite(timestamp) && timestamp > 0,
  )
    ? Math.min(...timestamps)
    : null
}
