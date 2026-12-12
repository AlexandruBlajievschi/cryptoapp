// @vitest-environment node
import { describe, expect, it, vi } from 'vitest'
import {
  deleteJson,
  getJson,
  HttpError,
  patchJson,
  postJson,
  putJson,
} from '../../src/lib/http'
import { jsonResponse, mockFetch } from '../support/api'

function waitUntilRequestIsAborted() {
  const api = mockFetch()
  api.mockImplementation(
    (_url, options) =>
      new Promise<Response>((_resolve, reject) => {
        const signal = options?.signal
        if (signal?.aborted) {
          reject(signal.reason)
          return
        }
        signal?.addEventListener('abort', () => reject(signal.reason), {
          once: true,
        })
      }),
  )
  return api
}

describe('HTTP requests: successful responses', () => {
  it('sends GET without a body and returns the parsed JSON', async () => {
    // Arrange
    const api = mockFetch().mockResolvedValue(jsonResponse({ name: 'Bitcoin' }))
    // Act
    const result = await getJson('/api/example')
    // Assert
    expect(result).toEqual({ name: 'Bitcoin' })
    expect(api).toHaveBeenCalledWith(
      '/api/example',
      expect.objectContaining({
        method: 'GET',
        body: undefined,
        headers: { Accept: 'application/json' },
      }),
    )
  })

  it('sends a POST body as JSON with the correct content type', async () => {
    // Arrange
    const api = mockFetch().mockResolvedValue(
      new Response(null, { status: 204 }),
    )
    // Act
    await postJson('/api/example', { name: 'Practice' })
    // Assert
    expect(api).toHaveBeenCalledWith(
      '/api/example',
      expect.objectContaining({
        method: 'POST',
        body: '{"name":"Practice"}',
        headers: {
          Accept: 'application/json',
          'Content-Type': 'application/json',
        },
      }),
    )
  })

  it('uses PUT for a replacement', async () => {
    // Arrange
    const api = mockFetch().mockResolvedValue(
      new Response(null, { status: 204 }),
    )
    // Act
    await putJson('/api/example', { name: 'Updated' })
    // Assert
    expect(api).toHaveBeenCalledWith(
      '/api/example',
      expect.objectContaining({ method: 'PUT', body: '{"name":"Updated"}' }),
    )
  })

  it('uses PATCH for a partial update', async () => {
    // Arrange
    const api = mockFetch().mockResolvedValue(
      new Response(null, { status: 204 }),
    )
    // Act
    await patchJson('/api/example', { name: 'Updated' })
    // Assert
    expect(api).toHaveBeenCalledWith(
      '/api/example',
      expect.objectContaining({ method: 'PATCH', body: '{"name":"Updated"}' }),
    )
  })

  it('sends DELETE without a request body', async () => {
    // Arrange
    const api = mockFetch().mockResolvedValue(
      new Response(null, { status: 204 }),
    )
    // Act
    await deleteJson('/api/example')
    // Assert
    expect(api).toHaveBeenCalledWith(
      '/api/example',
      expect.objectContaining({ method: 'DELETE', body: undefined }),
    )
  })

  it('returns undefined for a successful response with no content', async () => {
    // Arrange
    mockFetch().mockResolvedValue(new Response(null, { status: 204 }))
    // Act
    const result = await getJson('/api/example')
    // Assert
    expect(result).toBeUndefined()
  })
})

describe('HTTP requests: failures and cancellation', () => {
  it('preserves the 404 status so screens can distinguish missing records', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({}, 404))
    // Act
    const request = getJson('/api/example')
    // Assert
    await expect(request).rejects.toBeInstanceOf(HttpError)
    await expect(request).rejects.toMatchObject({ status: 404 })
  })

  it('preserves a service-unavailable status instead of returning empty data', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({}, 503))
    // Act
    const request = getJson('/api/example')
    // Assert
    await expect(request).rejects.toMatchObject({ status: 503 })
  })

  it('rejects malformed JSON', async () => {
    // Arrange
    mockFetch().mockResolvedValue(new Response('not json'))
    // Act
    const request = getJson('/api/example')
    // Assert
    await expect(request).rejects.toBeInstanceOf(SyntaxError)
  })

  it('reports a network failure to the caller', async () => {
    // Arrange
    mockFetch().mockRejectedValue(new TypeError('Network unavailable'))
    // Act
    const request = getJson('/api/example')
    // Assert
    await expect(request).rejects.toThrow('Network unavailable')
  })

  it('cancels the request when its caller aborts', async () => {
    // Arrange
    waitUntilRequestIsAborted()
    const caller = new AbortController()
    const request = getJson('/api/example', caller.signal)
    const result = expect(request).rejects.toMatchObject({ name: 'AbortError' })
    // Act
    caller.abort()
    // Assert
    await result
  })

  it('applies the 15-second timeout even when a caller signal is also supplied', async () => {
    // Arrange: make the timeout signal controllable without waiting 15 seconds.
    waitUntilRequestIsAborted()
    const timeout = new AbortController()
    const timeoutFactory = vi
      .spyOn(AbortSignal, 'timeout')
      .mockReturnValue(timeout.signal)
    const caller = new AbortController()
    const request = getJson('/api/example', caller.signal)
    const result = expect(request).rejects.toMatchObject({
      name: 'TimeoutError',
    })
    // Act
    timeout.abort(new DOMException('The request timed out.', 'TimeoutError'))
    // Assert
    await result
    expect(timeoutFactory).toHaveBeenCalledWith(15_000)
    expect(caller.signal.aborted).toBe(false)
  })
})
