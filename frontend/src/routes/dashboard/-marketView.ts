import type { MarketCoin } from '../../types/market'

export const marketColumns = [
  { field: 'rank', label: 'Rank', numeric: false },
  { field: 'name', label: 'Name', numeric: false },
  { field: 'symbol', label: 'Symbol', numeric: false },
  { field: 'priceUsd', label: 'Price (USD)', numeric: true },
  { field: 'change24hPercent', label: '24h change', numeric: true },
  { field: 'marketCapUsd', label: 'Market cap (USD)', numeric: true },
] as const

export type MarketSortField = (typeof marketColumns)[number]['field']
export type MarketSort = {
  field: MarketSortField
  direction: 'asc' | 'desc'
} | null

export function cycleMarketSort(
  current: MarketSort,
  field: MarketSortField,
): MarketSort {
  if (current?.field !== field) return { field, direction: 'asc' }
  return current.direction === 'asc' ? { field, direction: 'desc' } : null
}

const alphabeticOrder = new Intl.Collator('en', { sensitivity: 'base' })

export function selectMarketCoins(
  coins: readonly MarketCoin[],
  search: string,
  sort: MarketSort,
): MarketCoin[] {
  const term = search.trim().toLowerCase()
  const { field, direction } = sort ?? { field: 'rank', direction: 'asc' }
  const multiplier = direction === 'asc' ? 1 : -1

  return coins
    .filter(
      (coin) =>
        coin.name.toLowerCase().includes(term) ||
        coin.symbol.toLowerCase().includes(term),
    )
    .toSorted((a, b) => {
      let difference: number
      if (field === 'name' || field === 'symbol') {
        difference = alphabeticOrder.compare(a[field], b[field]) * multiplier
      } else {
        const aValid = Number.isFinite(a[field])
        const bValid = Number.isFinite(b[field])
        if (aValid !== bValid) return aValid ? -1 : 1
        difference = aValid ? (a[field] - b[field]) * multiplier : 0
      }
      return difference || a.rank - b.rank || a.id - b.id
    })
}
