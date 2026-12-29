import { expect, it } from 'vitest'
import { resolveWatchlist } from '../../src/routes/watchlist/-watchlistAccess'

const primary = {
  id: 7,
  name: 'My Watchlist',
  isDefault: true,
  coinIds: [1],
  coinLimit: 50,
}
const extra = {
  id: 8,
  name: 'Research',
  isDefault: false,
  coinIds: [2],
  coinLimit: 50,
}
const lists = [extra, primary]
const verified = { premium: true, failed: false }

it('uses the selected list for a verified Premium account', () => {
  expect(resolveWatchlist(lists, 8, verified)).toEqual({
    list: extra,
    canManage: true,
  })
})

it('uses the default when the selected ID no longer exists', () => {
  expect(resolveWatchlist(lists, 9, verified).list).toEqual(primary)
})

it('waits for verification before offering any action on a selected extra list', () => {
  expect(resolveWatchlist(lists, 8, { failed: false })).toEqual({
    list: undefined,
    canManage: false,
  })
})

it('limits stale Premium data to the default after a failed check', () => {
  expect(resolveWatchlist(lists, 8, { failed: true })).toEqual({
    list: { ...primary, coinLimit: 10 },
    canManage: false,
  })
  expect(primary.coinLimit).toBe(50)
})

it('respects a downgraded list response even before entitlements refresh', () => {
  const downgraded = { ...primary, coinLimit: 10 }
  expect(resolveWatchlist([downgraded], 8, verified)).toEqual({
    list: downgraded,
    canManage: false,
  })
})
