import { useEntitlements } from '../../lib/useEntitlements'
import { useWatchlistSelection } from './-WatchlistSelectionProvider'
import { resolveWatchlist } from './-watchlistAccess'
import { coinChangeMessage } from './-watchlistMessages'
import { useChangeCoin, useWatchlistsQuery } from './-watchlistQueries'

export function useWatchlist() {
  const plan = useEntitlements()
  const { session, entitlements, planCacheKey } = plan
  const userId = session.isSuccess ? session.data?.id : undefined
  const { selectedId, select } = useWatchlistSelection()
  const watchlist = useWatchlistsQuery(userId, planCacheKey, plan.isError)
  const change = useChangeCoin(userId)

  const lists = watchlist.data ?? []
  const { list, canManage } = resolveWatchlist(lists, selectedId, {
    premium: entitlements?.isPremium,
    failed: plan.isError || watchlist.isError,
  })

  return {
    session,
    watchlist,
    plan,
    lists,
    list,
    canManage,
    select,
    change,
    full: !!list && list.coinIds.length >= list.coinLimit,
    pending: change.isPending && change.variables.listId === list?.id,
    message: coinChangeMessage(list, change.variables, change.error),
  }
}
