import assert from 'node:assert/strict'
import { test } from 'node:test'
import {
  marketColumns,
  cycleMarketSort,
  selectMarketCoins,
} from '../src/routes/dashboard/-marketView.ts'

const fixture = [
  {
    id: 2,
    name: 'Litecoin',
    symbol: 'LTC',
    rank: 12,
    priceUsd: 90,
    change24hPercent: -3,
    marketCapUsd: 100,
    volume24hUsd: 10,
    lastUpdatedUtc: '2026-12-12T10:00:00Z',
  },
  {
    id: 1,
    name: 'Bitcoin',
    symbol: 'BTC',
    rank: 1,
    priceUsd: 60000,
    change24hPercent: 2,
    marketCapUsd: 1000,
    volume24hUsd: 20,
    lastUpdatedUtc: '2026-12-12T10:00:00Z',
  },
  {
    id: 1027,
    name: 'Ethereum',
    symbol: 'ETH',
    rank: 2,
    priceUsd: 3000,
    change24hPercent: 0,
    marketCapUsd: 500,
    volume24hUsd: 15,
    lastUpdatedUtc: '2026-12-12T10:00:00Z',
  },
]
const ids = (coins) => coins.map((coin) => coin.id)

for (const [term, expected] of [
  [' BITCOIN ', [1]],
  ['bTc', [1]],
  ['coin', [1, 2]],
  ['eth', [1027]],
  ['', [1, 1027, 2]],
  ['   ', [1, 1027, 2]],
  ['no-such-coin', []],
]) {
  test(`search by name/symbol: ${JSON.stringify(term)}`, () => {
    assert.deepEqual(ids(selectMarketCoins(fixture, term, null)), expected)
  })
}

const expectedSorts = {
  rank: { asc: [1, 1027, 2], desc: [2, 1027, 1] },
  name: { asc: [1, 1027, 2], desc: [2, 1027, 1] },
  symbol: { asc: [1, 1027, 2], desc: [2, 1027, 1] },
  priceUsd: { asc: [2, 1027, 1], desc: [1, 1027, 2] },
  change24hPercent: { asc: [2, 1027, 1], desc: [1, 1027, 2] },
  marketCapUsd: { asc: [2, 1027, 1], desc: [1, 1027, 2] },
}
for (const { field } of marketColumns) {
  for (const direction of ['asc', 'desc']) {
    test(`sort ${field} ${direction} without mutating cached data`, () => {
      const frozen = Object.freeze(
        fixture.map((coin) => Object.freeze({ ...coin })),
      )
      assert.deepEqual(
        ids(selectMarketCoins(frozen, '', { field, direction })),
        expectedSorts[field][direction],
      )
      assert.deepEqual(ids([...frozen]), [2, 1, 1027])
    })
  }
  test(`${field} cycles ascending, descending, default`, () => {
    const first = cycleMarketSort(null, field)
    assert.deepEqual(first, { field, direction: 'asc' })
    const second = cycleMarketSort(first, field)
    assert.deepEqual(second, { field, direction: 'desc' })
    const third = cycleMarketSort(second, field)
    assert.equal(third, null)
    assert.deepEqual(ids(selectMarketCoins(fixture, '', third)), [1, 1027, 2])
  })
}

test('changing columns starts the new column ascending', () => {
  assert.deepEqual(
    cycleMarketSort({ field: 'name', direction: 'desc' }, 'priceUsd'),
    { field: 'priceUsd', direction: 'asc' },
  )
})
test('alphabetical ordering ignores case', () => {
  const mixed = fixture.map((coin) => ({
    ...coin,
    name: coin.name.toUpperCase(),
  }))
  mixed[0].name = 'litecoin'
  assert.deepEqual(
    ids(selectMarketCoins(mixed, '', { field: 'name', direction: 'asc' })),
    [1, 1027, 2],
  )
})

test('search and sort compose', () => {
  assert.deepEqual(
    ids(
      selectMarketCoins(fixture, 'coin', {
        field: 'priceUsd',
        direction: 'asc',
      }),
    ),
    [2, 1],
  )
})
test('ties use rank then ID consistently', () => {
  const tied = fixture.map((coin) => ({ ...coin, priceUsd: 5 }))
  assert.deepEqual(
    ids(selectMarketCoins(tied, '', { field: 'priceUsd', direction: 'desc' })),
    [1, 1027, 2],
  )
  assert.deepEqual(
    ids(
      selectMarketCoins(
        tied.map((coin) => ({ ...coin, rank: 1 })),
        '',
        { field: 'priceUsd', direction: 'asc' },
      ),
    ),
    [1, 2, 1027],
  )
})
test('unavailable values sort last in either direction', () => {
  const coins = fixture.map((coin) =>
    coin.id === 1 ? { ...coin, priceUsd: NaN } : coin,
  )
  assert.deepEqual(
    ids(selectMarketCoins(coins, '', { field: 'priceUsd', direction: 'asc' })),
    [2, 1027, 1],
  )
  assert.deepEqual(
    ids(selectMarketCoins(coins, '', { field: 'priceUsd', direction: 'desc' })),
    [1027, 2, 1],
  )
})
test('empty loaded dataset stays empty', () => {
  assert.deepEqual(
    selectMarketCoins([], 'bitcoin', { field: 'priceUsd', direction: 'desc' }),
    [],
  )
})
test('each view uses the latest snapshot', () => {
  const newer = fixture.map((coin) =>
    coin.id === 2 ? { ...coin, priceUsd: 90000 } : coin,
  )
  assert.deepEqual(
    ids(
      selectMarketCoins(newer, 'coin', {
        field: 'priceUsd',
        direction: 'desc',
      }),
    ),
    [2, 1],
  )
})
