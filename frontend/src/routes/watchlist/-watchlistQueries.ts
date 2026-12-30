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
import { recheckDeniedPlan } from '../../lib/useEntitlements'
import { recheckSession } from '../../lib/useSession'

export function useWatchlistsQuery(
  userId: string | undefined,
  planCacheKey: string | undefined,
  planFailed: boolean,
) {
  return useQuery({
    queryKey: ['watchlist', userId, planCacheKey],
    enabled: !!userId && (planCacheKey !== undefined || planFailed),
    staleTime: 60_000,
    retry: false,
    gcTime: 0,
    queryFn: async ({ signal, client }) => {
      try {
        return await getWatchlists(signal)
      } catch (error) {
        if (error instanceof HttpError && error.status === 401)
          void recheckSession(client)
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
  if (status === 401) return recheckSession(client)

  if (status === 403 && userId) void recheckDeniedPlan(client, userId)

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
