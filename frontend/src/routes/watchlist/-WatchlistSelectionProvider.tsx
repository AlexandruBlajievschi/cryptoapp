import {
  createContext,
  useContext,
  useEffect,
  useState,
  type ReactNode,
} from 'react'
import { useEntitlements } from '../../lib/useEntitlements'

type Selection = {
  selectedId?: number
  select: (id: number) => void
}

const SelectionContext = createContext<Selection | null>(null)

export function WatchlistSelectionProvider({
  children,
}: {
  children: ReactNode
}) {
  const { session, planCacheKey } = useEntitlements()
  const userId = session.isSuccess ? session.data?.id : undefined
  const [selectedId, select] = useState<number>()

  // Selection follows navigation, but expires when this account or plan ends.
  useEffect(() => {
    return () => select(undefined)
  }, [userId, planCacheKey])

  return (
    <SelectionContext value={{ selectedId, select }}>
      {children}
    </SelectionContext>
  )
}

export function useWatchlistSelection() {
  const selection = useContext(SelectionContext)
  if (!selection) throw new Error('Missing watchlist selection provider')
  return selection
}
