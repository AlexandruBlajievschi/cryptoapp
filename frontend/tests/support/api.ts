import { vi } from 'vitest'
import { marketSentiment } from './coins'

export const freePlan = {
  plan: 'Free',
  canManageBilling: false,
  isPremium: false,
  currentPeriodEndUtc: null,
  cancelAtPeriodEnd: false,
}

export function mockFetch(
  loadSentiment = async () => jsonResponse({ data: marketSentiment }),
) {
  const fetchMock = vi.fn<typeof fetch>()
  fetchMock.mockRejectedValue(
    new Error('This test did not arrange an API response.'),
  )
  // Public page tests arrange only the feature's own API calls.
  vi.stubGlobal('fetch', (url: RequestInfo | URL, options?: RequestInit) => {
    if (url === '/api/me')
      return Promise.resolve(new Response(null, { status: 401 }))
    if (url === '/api/market/sentiment') return loadSentiment()
    return fetchMock(url, options)
  })
  return fetchMock
}

export function jsonResponse(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

export function marketResponse(
  data: unknown,
  status: 'HIT' | 'MISS' | 'STALE',
) {
  const response = jsonResponse({ data })
  response.headers.set('X-Cache', status)
  return response
}

export function pendingResponse() {
  let finish!: (response: Response) => void
  const response = new Promise<Response>((resolve) => {
    finish = resolve
  })
  return { response, finish }
}
