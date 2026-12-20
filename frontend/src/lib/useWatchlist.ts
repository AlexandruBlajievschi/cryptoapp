import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { changeWatchlist, getWatchlist } from '../api/watchlist'
import { HttpError } from './http'
import { sessionKey, useSession } from './useSession'

export function useWatchlist() {
  const client = useQueryClient()
  const session = useSession()
  const userId = session.isSuccess ? session.data?.id : undefined
  const queryKey = ['watchlist', userId] as const
  const watchlist = useQuery({
    queryKey,
    enabled: !!userId,
    retry: false,
    gcTime: 0,
    queryFn: async ({ signal }) => {
      try {
        return await getWatchlist(signal)
      } catch (error) {
        if (error instanceof HttpError && error.status === 401)
          void client.invalidateQueries({ queryKey: sessionKey })
        throw error
      }
    },
  })
  const change = useMutation({
    mutationFn: changeWatchlist,
    networkMode: 'always',
    retry: false,
    gcTime: 0,
    onSettled: async (_, error, { listId }) => {
      if (error instanceof HttpError && error.status === 401)
        await client.invalidateQueries({ queryKey: sessionKey })
      // An expired session or a change in another tab can replace the active list.
      if (client.getQueryData<{ id: number }>(queryKey)?.id === listId)
        await client.invalidateQueries({ queryKey })
    },
  })
  const list = watchlist.data
  const full = !!list && list.coinIds.length >= list.coinLimit
  const current = change.variables?.listId === list?.id
  const pending = current && change.isPending
  const changedElsewhere =
    list &&
    change.variables &&
    list.coinIds.includes(change.variables.coinId) !== change.variables.remove
  let message: string | undefined
  if (current && change.isError && !changedElsewhere) {
    const status =
      change.error instanceof HttpError ? change.error.status : undefined
    if (status === 409 && full) message = undefined
    else if (status === 404)
      message = 'This coin or watchlist is no longer available.'
    else if (status === 503 || status === 504)
      message = 'The service is temporarily unavailable. Try again shortly.'
    else message = 'Could not update your watchlist. Please try again.'
  }

  return { session, watchlist, list, full, message, pending, change }
}
