import type { Watchlist, CoinChange } from '../../api/watchlist'
import { HttpError } from '../../lib/http'

export function coinChangeMessage(
  list: Watchlist | undefined,
  action: CoinChange | undefined,
  error: Error | null,
) {
  if (!error || !list || action?.listId !== list.id) return

  // Another tab may already have completed the requested change.
  const saved = list.coinIds.includes(action.coinId)
  const desiredMembership = !action.remove
  if (saved === desiredMembership) return

  const status = error instanceof HttpError ? error.status : undefined
  if (status === 409 && list.coinIds.length >= list.coinLimit) return
  if (status === 403) return 'Watchlist access changed. Check your plan.'
  if (status === 404) return 'This coin or watchlist is no longer available.'
  if (status === 503 || status === 504)
    return 'The service is temporarily unavailable. Try again shortly.'
  return 'Could not update your watchlist. Please try again.'
}

export function creationMessage(error: Error | null) {
  if (!error) return
  if (error instanceof HttpError) {
    if (error.status === 403)
      return 'Premium access is required to create a watchlist.'
    if (error.status === 409) return 'You can have up to five watchlists.'
    if (error.status === 400) return 'Enter a valid name up to 100 characters.'
  }
  return 'Could not create watchlist. Please try again.'
}
