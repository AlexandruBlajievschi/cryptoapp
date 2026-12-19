import { vi } from 'vitest'

export function mockFetch() {
  const fetchMock = vi.fn<typeof fetch>()
  fetchMock.mockRejectedValue(
    new Error('This test did not arrange an API response.'),
  )
  // Public page tests arrange only the feature's own API calls.
  vi.stubGlobal('fetch', (url: RequestInfo | URL, options?: RequestInit) =>
    url === '/api/me'
      ? Promise.resolve(new Response(null, { status: 401 }))
      : fetchMock(url, options),
  )
  return fetchMock
}

export function jsonResponse(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}

export function pendingResponse() {
  let finish!: (response: Response) => void
  const response = new Promise<Response>((resolve) => {
    finish = resolve
  })
  return { response, finish }
}
