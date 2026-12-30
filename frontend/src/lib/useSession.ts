import { useEffect } from 'react'
import {
  useQuery,
  useQueryClient,
  type QueryClient,
} from '@tanstack/react-query'
import { getCurrentUser } from '../api/auth'

export const sessionKey = ['session'] as const
const sessionFreshness = 5 * 60_000
const channel =
  typeof window.BroadcastChannel === 'function'
    ? new BroadcastChannel('cryptoguide-session')
    : undefined

// Multiple protected requests can fail together. Share the in-flight check.
export function recheckSession(client: QueryClient) {
  return client.refetchQueries(
    { queryKey: sessionKey, type: 'active' },
    { cancelRefetch: false },
  )
}

function clearSession(client: QueryClient) {
  // A response started before logout must not restore the former account.
  void client.cancelQueries({ queryKey: sessionKey })
  client.setQueryData(sessionKey, null)
}

export function signedOut(client: QueryClient) {
  clearSession(client)
  channel?.postMessage('signed-out')
}

export function signedIn(client: QueryClient) {
  channel?.postMessage('session-changed')
  return client.invalidateQueries({ queryKey: sessionKey })
}

export function useSessionSync() {
  const client = useQueryClient()
  useEffect(() => {
    function receive(event: MessageEvent) {
      if (event.data === 'signed-out') clearSession(client)
      if (event.data === 'session-changed') {
        // Drop the previous identity before asking the server who signed in.
        void client.resetQueries({ queryKey: sessionKey })
      }
    }
    channel?.addEventListener('message', receive)
    return () => channel?.removeEventListener('message', receive)
  }, [client])
}

export function useSession() {
  return useQuery({
    queryKey: sessionKey,
    queryFn: async ({ signal }) => {
      // Skip the cancelled first mount in development StrictMode.
      await Promise.resolve()
      signal.throwIfAborted()
      return getCurrentUser(signal)
    },
    retry: false,
    staleTime: sessionFreshness,
    refetchOnMount: false,
    refetchOnWindowFocus: true,
    refetchOnReconnect: true,
  })
}
