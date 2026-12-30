import { createContext, useContext, useEffect, useRef, useState } from 'react'
import { useLocation } from '@tanstack/react-router'
import {
  useQuery,
  useQueryClient,
  type QueryClient,
} from '@tanstack/react-query'
import { getEntitlements } from '../api/billing'
import { HttpError } from './http'
import { recheckSession, useSession } from './useSession'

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

// A 403 carries no replacement plan. Concurrent denials share the same read.
export function recheckDeniedPlan(client: QueryClient, userId: string) {
  return client.refetchQueries(
    { queryKey: ['entitlements', userId], type: 'active' },
    { cancelRefetch: false },
  )
}

function usePeriodEnd(
  end: string | null | undefined,
  refetch: () => Promise<unknown>,
) {
  const [expiredEnd, setExpiredEnd] = useState<string>()
  useEffect(() => {
    if (!end) return
    const expiresAt = Date.parse(end)
    let timer: number
    const schedule = () => {
      window.clearTimeout(timer)
      const remaining = expiresAt - Date.now()
      if (remaining <= 0) {
        document.removeEventListener('visibilitychange', schedule)
        setExpiredEnd(end)
        void refetch()
        return
      }
      // A monthly subscription can outlast the browser's signed 32-bit timer.
      timer = window.setTimeout(schedule, Math.min(remaining, 2_147_483_647))
    }
    document.addEventListener('visibilitychange', schedule)
    schedule()
    return () => {
      window.clearTimeout(timer)
      document.removeEventListener('visibilitychange', schedule)
    }
  }, [end, refetch])
  return !!end && expiredEnd === end
}

export function usePlanState() {
  const billingReturn = useLocation({
    select: ({ pathname, searchStr }) => {
      if (pathname !== '/premium') return null
      const params = new URLSearchParams(searchStr)
      if (params.get('checkout') === 'success') return 'checkout'
      return params.get('portal') === 'return' ? 'portal' : null
    },
  })
  const checkoutSuccess = billingReturn === 'checkout'
  const session = useSession()
  const userId = session.isSuccess ? session.data?.id : undefined
  const client = useQueryClient()
  const [account, setAccount] = useState(userId)
  const [previousReturn, setPreviousReturn] = useState(billingReturn)
  const [billingVisit, setBillingVisit] = useState(0)
  const [phase, setPhase] = useState<Confirmation>(
    checkoutSuccess ? 'checking' : 'finished',
  )
  if (previousReturn !== billingReturn) {
    setPreviousReturn(billingReturn)
    if (billingReturn) setBillingVisit(billingVisit + 1)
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
    // Start fresh on each billing return. Keep its result on exit.
    queryKey: ['entitlements', userId, billingVisit],
    enabled: !!userId && phase !== 'timeout',
    gcTime: 0,
    retry: false,
    staleTime: Infinity,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    queryFn: async ({ signal, client }) => {
      try {
        return await getEntitlements(signal)
      } catch (error) {
        if (
          !signal.aborted &&
          error instanceof HttpError &&
          error.status === 401
        )
          void recheckSession(client)
        throw error
      }
    },
    refetchInterval: ({ state }) => {
      if (
        !checking ||
        state.status !== 'success' ||
        state.fetchStatus !== 'idle' ||
        state.data?.isPremium
      )
        return false
      // Avoid scheduling a final poll that would race the timeout.
      return Date.now() + pollInterval < deadline.current ? pollInterval : false
    },
  })

  const end = query.data?.currentPeriodEndUtc
  const expired = usePeriodEnd(end, query.refetch)
  const unauthorized =
    query.error instanceof HttpError && query.error.status === 401
  const displayPlan =
    userId && !expired && !unauthorized ? query.data : undefined
  const confirmed =
    query.isSuccess && query.fetchStatus === 'idle' && !session.isFetching
  const active = confirmed && displayPlan?.isPremium
  const failed = query.isError && !query.isFetching
  const waiting = checking && !active && !failed
  if (checking && active) setPhase('finished')

  useEffect(() => {
    if (!waiting) return
    deadline.current = Date.now() + confirmationWindow
    const timer = window.setTimeout(() => {
      setPhase('timeout')
      void client.cancelQueries({
        queryKey: ['entitlements', userId, billingVisit],
        exact: true,
      })
    }, confirmationWindow)
    return () => window.clearTimeout(timer)
  }, [client, userId, waiting, billingVisit])

  return {
    session,
    portalReturn: billingReturn === 'portal',
    planCacheKey: displayPlan?.plan,
    displayPlan: phase === 'finished' ? displayPlan : undefined,
    entitlements: confirmed && phase === 'finished' ? displayPlan : undefined,
    waiting,
    timedOut: phase === 'timeout',
    isError: failed,
    retry: () => {
      if (phase === 'timeout') setPhase('checking')
      return query.refetch({ cancelRefetch: false })
    },
  }
}
