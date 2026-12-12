// @vitest-environment node
import { describe, expect, it } from 'vitest'
import {
  cycleMarketSort,
  selectMarketCoins,
} from '../../src/routes/dashboard/-marketView'
import { bitcoin, ethereum, litecoin } from '../support/coins'

// Every scenario uses frozen source data: accidental in-place sorting would fail.
const loadedCoins = Object.freeze([
  Object.freeze({ ...litecoin }),
  Object.freeze({ ...bitcoin }),
  Object.freeze({ ...ethereum }),
])

describe('Searching the loaded market', () => {
  it('finds a coin by its full name, ignoring case and surrounding spaces', () => {
    // Arrange
    const search = ' BITCOIN '
    // Act
    const result = selectMarketCoins(loadedCoins, search, null)
    // Assert
    expect(result).toEqual([bitcoin])
  })
  it('finds a coin by its symbol', () => {
    const result = selectMarketCoins(loadedCoins, 'bTc', null)
    expect(result).toEqual([bitcoin])
  })
  it('finds partial name matches', () => {
    const result = selectMarketCoins(loadedCoins, 'coin', null)
    expect(result).toEqual([bitcoin, litecoin])
  })
  it('shows all coins for a blank search in default rank order', () => {
    const result = selectMarketCoins(loadedCoins, '   ', null)
    expect(result).toEqual([bitcoin, ethereum, litecoin])
  })
  it('returns no matches for an unknown name', () => {
    const result = selectMarketCoins(loadedCoins, 'no-such-coin', null)
    expect(result).toEqual([])
  })
  it('handles an empty loaded market', () => {
    expect(selectMarketCoins([], 'bitcoin', null)).toEqual([])
  })
})

describe('Sorting without changing the source coins', () => {
  it('sorts rank from highest ranked to lowest ranked', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'rank',
      direction: 'asc',
    })
    expect(result).toEqual([bitcoin, ethereum, litecoin])
  })
  it('sorts rank in reverse order', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'rank',
      direction: 'desc',
    })
    expect(result).toEqual([litecoin, ethereum, bitcoin])
  })
  it('sorts coin names from A to Z', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'name',
      direction: 'asc',
    })
    expect(result).toEqual([bitcoin, ethereum, litecoin])
  })
  it('sorts coin names from Z to A', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'name',
      direction: 'desc',
    })
    expect(result).toEqual([litecoin, ethereum, bitcoin])
  })
  it('sorts symbols from A to Z', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'symbol',
      direction: 'asc',
    })
    expect(result).toEqual([bitcoin, ethereum, litecoin])
  })
  it('sorts symbols from Z to A', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'symbol',
      direction: 'desc',
    })
    expect(result).toEqual([litecoin, ethereum, bitcoin])
  })
  it('sorts prices numerically from low to high', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'priceUsd',
      direction: 'asc',
    })
    expect(result).toEqual([litecoin, ethereum, bitcoin])
  })
  it('sorts prices numerically from high to low', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'priceUsd',
      direction: 'desc',
    })
    expect(result).toEqual([bitcoin, ethereum, litecoin])
  })
  it('sorts changes from negative through zero to positive', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'change24hPercent',
      direction: 'asc',
    })
    expect(result).toEqual([ethereum, litecoin, bitcoin])
  })
  it('sorts changes from positive through zero to negative', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'change24hPercent',
      direction: 'desc',
    })
    expect(result).toEqual([bitcoin, litecoin, ethereum])
  })
  it('sorts market caps from low to high', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'marketCapUsd',
      direction: 'asc',
    })
    expect(result).toEqual([litecoin, ethereum, bitcoin])
  })
  it('sorts market caps from high to low', () => {
    const result = selectMarketCoins(loadedCoins, '', {
      field: 'marketCapUsd',
      direction: 'desc',
    })
    expect(result).toEqual([bitcoin, ethereum, litecoin])
  })
  it('keeps the original array order after sorting a filtered view', () => {
    // Arrange
    const originalOrder = [...loadedCoins]
    // Act
    const result = selectMarketCoins(loadedCoins, 'coin', {
      field: 'priceUsd',
      direction: 'asc',
    })
    // Assert
    expect(result).toEqual([litecoin, bitcoin])
    expect(loadedCoins).toEqual(originalOrder)
    expect(result).not.toBe(loadedCoins)
  })
  it('breaks equal-price ties using rank', () => {
    const tiedCoins = loadedCoins.map((coin) => ({ ...coin, priceUsd: 5 }))
    const result = selectMarketCoins(tiedCoins, '', {
      field: 'priceUsd',
      direction: 'desc',
    })
    expect(result.map((coin) => coin.name)).toEqual([
      'Bitcoin',
      'Ethereum',
      'Litecoin',
    ])
  })
  it('breaks equal-price and equal-rank ties using the coin ID', () => {
    const tiedCoins = loadedCoins.map((coin) => ({
      ...coin,
      priceUsd: 5,
      rank: 1,
    }))
    const result = selectMarketCoins(tiedCoins, '', {
      field: 'priceUsd',
      direction: 'asc',
    })
    expect(result.map((coin) => coin.id)).toEqual([1, 2, 1027])
  })
  it('sorts names alphabetically even when their capitalization differs', () => {
    const mixedCaseCoins = [
      { ...bitcoin, name: 'bitcoin' },
      { ...ethereum, name: 'ETHEREUM' },
    ]
    const result = selectMarketCoins(mixedCaseCoins, '', {
      field: 'name',
      direction: 'asc',
    })
    expect(result.map((coin) => coin.id)).toEqual([1, 1027])
  })
  it('keeps unavailable prices last in both directions', () => {
    const unavailableBitcoin = { ...bitcoin, priceUsd: NaN }
    const coins = [unavailableBitcoin, ethereum, litecoin]
    expect(
      selectMarketCoins(coins, '', { field: 'priceUsd', direction: 'asc' }),
    ).toEqual([litecoin, ethereum, unavailableBitcoin])
    expect(
      selectMarketCoins(coins, '', { field: 'priceUsd', direction: 'desc' }),
    ).toEqual([ethereum, litecoin, unavailableBitcoin])
  })
  it('recomputes order when a new price snapshot arrives', () => {
    const moreExpensiveLitecoin = { ...litecoin, priceUsd: 80000 }
    const result = selectMarketCoins([bitcoin, moreExpensiveLitecoin], '', {
      field: 'priceUsd',
      direction: 'desc',
    })
    expect(result).toEqual([moreExpensiveLitecoin, bitcoin])
  })
})

describe('Clicking column headings', () => {
  it('starts a new column in ascending order', () => {
    expect(cycleMarketSort(null, 'name')).toEqual({
      field: 'name',
      direction: 'asc',
    })
  })
  it('changes the second click to descending order', () => {
    expect(
      cycleMarketSort({ field: 'name', direction: 'asc' }, 'name'),
    ).toEqual({ field: 'name', direction: 'desc' })
  })
  it('restores default rank order on the third click', () => {
    // Arrange
    const currentSort = { field: 'name', direction: 'desc' } as const
    // Act
    const nextSort = cycleMarketSort(currentSort, 'name')
    // Assert
    expect(nextSort).toBeNull()
    expect(selectMarketCoins(loadedCoins, 'coin', nextSort)).toEqual([
      bitcoin,
      litecoin,
    ])
  })
  it('starts ascending when the user switches columns', () => {
    expect(
      cycleMarketSort({ field: 'name', direction: 'desc' }, 'priceUsd'),
    ).toEqual({ field: 'priceUsd', direction: 'asc' })
  })
})
