import { useQuery, useQueryClient } from '@tanstack/react-query'
import { getEntitlements } from '../api/billing'
import { HttpError } from './http'
import { sessionKey, useSession } from './useSession'

export function useEntitlements() {
  const session = useSession()
  const userId = session.isSuccess ? session.data?.id : undefined
  const client = useQueryClient()
  const query = useQuery({
    queryKey: ['entitlements', userId],
    enabled: !!userId,
    gcTime: 0,
    retry: false,
    staleTime: 60_000,
    refetchOnMount: 'always',
    refetchOnWindowFocus: 'always',
    refetchOnReconnect: 'always',
    queryFn: async ({ signal }) => {
      try {
        return await getEntitlements(signal)
      } catch (error) {
        if (error instanceof HttpError && error.status === 401)
          void client.invalidateQueries({ queryKey: sessionKey })
        throw error
      }
    },
    refetchInterval: ({ state }) => {
      if (state.status !== 'success' || state.fetchStatus !== 'idle')
        return false
      const end = state.data?.currentPeriodEndUtc
      return end
        ? Math.max(1, Math.min(60_000, Date.parse(end) - Date.now()))
        : 60_000
    },
  })

  // A background refresh can keep the previous successful response in the cache.
  const confirmed =
    userId &&
    !session.isFetching &&
    query.isSuccess &&
    query.fetchStatus === 'idle' &&
    !query.isStale
  return {
    session,
    entitlements: confirmed ? query.data : undefined,
    isError: query.isError && !query.isFetching,
    retry: query.refetch,
  }
}
