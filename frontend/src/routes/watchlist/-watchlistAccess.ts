import type { Watchlist } from '../../api/watchlist'

const freeLimit = 10

export function resolveWatchlist(
  lists: Watchlist[],
  selectedId: number | undefined,
  { premium, failed }: { premium?: boolean; failed: boolean },
) {
  const primary = lists.find((list) => list.isDefault)
  if (!primary) return { list: undefined, canManage: false }

  // Never redirect an action on an extra list while the plan is being checked.
  if (
    premium === undefined &&
    !failed &&
    selectedId !== undefined &&
    selectedId !== primary.id
  )
    return { list: undefined, canManage: false }

  // A fresh list response can reflect a downgrade before the plan refreshes.
  if (premium && !failed && primary.coinLimit > freeLimit) {
    const selected = lists.find((list) => list.id === selectedId)
    return { list: selected ?? primary, canManage: true }
  }

  const coinLimit = Math.min(primary.coinLimit, freeLimit)
  return { list: { ...primary, coinLimit }, canManage: false }
}
