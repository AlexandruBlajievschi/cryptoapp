import { useQuery, useQueryClient } from '@tanstack/react-query'
import { getProgress } from '../../api/progress'
import { recheckSession, useSession } from '../../lib/useSession'
import { HttpError } from '../../lib/http'

export function useProgress() {
  const client = useQueryClient()
  const session = useSession()
  const userId = session.isSuccess ? session.data?.id : undefined
  const queryKey = ['progress', userId] as const
  const progress = useQuery({
    queryKey,
    enabled: !!userId,
    staleTime: 5 * 60_000,
    // Discard the private cache when its last observer leaves or switches account.
    gcTime: 0,
    retry: false,
    queryFn: async ({ signal, client }) => {
      try {
        return await getProgress(signal)
      } catch (error) {
        if (error instanceof HttpError && error.status === 401)
          void recheckSession(client)
        throw error
      }
    },
  })

  async function refresh() {
    if (!userId) return
    // An initial read may still be in flight when the first quiz finishes.
    await client.cancelQueries({ queryKey })
    await client.invalidateQueries({ queryKey })
  }

  return {
    userId,
    progress,
    refresh,
    guest: session.isSuccess && !session.data,
  }
}
