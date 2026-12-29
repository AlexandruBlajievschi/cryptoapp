import {
  useMutation,
  useQuery,
  useQueryClient,
  type QueryClient,
} from '@tanstack/react-query'
import {
  changeWatchlist,
  createWatchlist,
  getWatchlists,
} from '../../api/watchlist'
import { HttpError } from '../../lib/http'
import { sessionKey } from '../../lib/useSession'

export function useWatchlistsQuery(
  userId: string | undefined,
  planCacheKey: string | undefined,
  planFailed: boolean,
) {
  const client = useQueryClient()
  return useQuery({
    queryKey: ['watchlist', userId, planCacheKey],
    enabled: !!userId && (planCacheKey !== undefined || planFailed),
    retry: false,
    gcTime: 0,
    queryFn: async ({ signal }) => {
      try {
        return await getWatchlists(signal)
      } catch (error) {
        if (error instanceof HttpError && error.status === 401)
          void client.invalidateQueries({ queryKey: sessionKey })
        throw error
      }
    },
  })
}

async function refreshAfterWrite(
  client: QueryClient,
  userId: string | undefined,
  error: Error | null,
) {
  const status = error instanceof HttpError ? error.status : undefined
  if (status === 401) return client.invalidateQueries({ queryKey: sessionKey })

  // The server can hide a list with 404 after a downgrade.
  if (status === 403 || status === 404)
    void client.invalidateQueries({ queryKey: ['entitlements', userId] })

  await client.invalidateQueries({ queryKey: ['watchlist', userId] })
}

function useWriteOptions(userId: string | undefined) {
  const client = useQueryClient()
  return {
    networkMode: 'always' as const,
    retry: false,
    gcTime: 0,
    onSettled: (_: unknown, error: Error | null) =>
      refreshAfterWrite(client, userId, error),
  }
}

export function useChangeCoin(userId: string | undefined) {
  return useMutation({
    ...useWriteOptions(userId),
    mutationKey: ['changeCoin', userId],
    mutationFn: changeWatchlist,
  })
}

export function useCreateWatchlist(userId: string | undefined) {
  return useMutation({
    ...useWriteOptions(userId),
    mutationKey: ['createList', userId],
    mutationFn: createWatchlist,
  })
}
