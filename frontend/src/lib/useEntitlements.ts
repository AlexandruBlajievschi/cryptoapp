import { createContext, useContext, useEffect, useRef, useState } from 'react'
import { useLocation } from '@tanstack/react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { getEntitlements } from '../api/billing'
import { HttpError } from './http'
import { sessionKey, useSession } from './useSession'

type Confirmation = 'checking' | 'timeout' | 'finished'
const pollInterval = 2_000
const confirmationWindow = 30_000

export const EntitlementsContext = createContext<ReturnType<
  typeof usePlanState
> | null>(null)

export function useEntitlements() {
  const value = useContext(EntitlementsContext)
  if (!value) throw new Error('Missing entitlement provider')
  return value
}

export function usePlanState() {
  const checkoutSuccess = useLocation({
    select: ({ pathname, searchStr }) =>
      pathname === '/premium' &&
      new URLSearchParams(searchStr).get('checkout') === 'success',
  })
  const session = useSession()
  const userId = session.isSuccess ? session.data?.id : undefined
  const client = useQueryClient()
  const [account, setAccount] = useState(userId)
  const [wasSuccess, setWasSuccess] = useState(checkoutSuccess)
  const [phase, setPhase] = useState<Confirmation>(
    checkoutSuccess ? 'checking' : 'finished',
  )
  if (wasSuccess !== checkoutSuccess) {
    setWasSuccess(checkoutSuccess)
    setPhase(checkoutSuccess ? 'checking' : 'finished')
  }
  // A return belongs only to the first signed-in account on this visit.
  if (account !== userId) {
    setAccount(userId)
    if (account) setPhase('finished')
  }
  const checking = phase === 'checking' && !!userId
  const deadline = useRef(0)
  const query = useQuery({
    // A Checkout return needs a fresh result even when the header has a cached plan.
    queryKey: ['entitlements', userId, checkoutSuccess],
    enabled: !!userId && phase !== 'timeout',
    gcTime: 0,
    retry: false,
    staleTime: 60_000,
    refetchOnMount: 'always',
    refetchOnWindowFocus: checking ? false : 'always',
    refetchOnReconnect: checking ? false : 'always',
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
      // Avoid scheduling a final poll that would race the timeout.
      if (checking && !end)
        return Date.now() + pollInterval < deadline.current
          ? pollInterval
          : false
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
  const active = confirmed && query.data.isPremium
  const failed = query.isError && !query.isFetching
  const waiting = checking && !active && !failed
  if (checking && active) setPhase('finished')

  useEffect(() => {
    if (!waiting) return
    deadline.current = Date.now() + confirmationWindow
    const timer = window.setTimeout(() => {
      setPhase('timeout')
      void client.cancelQueries({
        queryKey: ['entitlements', userId, checkoutSuccess],
        exact: true,
      })
    }, confirmationWindow)
    return () => window.clearTimeout(timer)
  }, [client, userId, waiting, checkoutSuccess])

  return {
    session,
    // Stable during refetches. Only entitlements below can authorize UI actions.
    planCacheKey: query.data?.plan,
    entitlements:
      confirmed && (phase === 'finished' || active) ? query.data : undefined,
    waiting,
    timedOut: phase === 'timeout',
    isError: failed,
    retry: () => {
      if (phase === 'timeout') setPhase('checking')
      return query.refetch({ cancelRefetch: false })
    },
  }
}
