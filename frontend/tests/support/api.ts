import { vi } from 'vitest'

export function mockFetch() {
  const fetchMock = vi.fn<typeof fetch>()
  fetchMock.mockRejectedValue(
    new Error('This test did not arrange an API response.'),
  )
  vi.stubGlobal('fetch', fetchMock)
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
