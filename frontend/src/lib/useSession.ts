import { useQuery } from '@tanstack/react-query'
import { getCurrentUser } from '../api/auth'

export const sessionKey = ['session'] as const

export function useSession() {
  return useQuery({
    queryKey: sessionKey,
    queryFn: ({ signal }) => getCurrentUser(signal),
    retry: false,
    staleTime: 15_000,
    refetchOnWindowFocus: 'always',
    refetchInterval: (query) => (query.state.data ? 60_000 : false),
  })
}
