export class HttpError extends Error {
  readonly status: number

  constructor(status: number) {
    super(`Request failed (HTTP ${status}).`)
    this.name = 'HttpError'
    this.status = status
  }
}

async function requestJson<T>(
  url: string,
  method: string,
  body?: unknown,
  signal?: AbortSignal,
): Promise<T> {
  const timeoutSignal = AbortSignal.timeout(15_000)
  const headers: Record<string, string> = { Accept: 'application/json' }
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json'
  }

  const response = await fetch(url, {
    method,
    headers,
    body: body === undefined ? undefined : JSON.stringify(body),
    signal: signal ? AbortSignal.any([signal, timeoutSignal]) : timeoutSignal,
  })

  if (!response.ok) {
    throw new HttpError(response.status)
  }

  const text = await response.text()
  return text ? (JSON.parse(text) as T) : (undefined as T)
}

export function getJson<T>(url: string, signal?: AbortSignal): Promise<T> {
  return requestJson<T>(url, 'GET', undefined, signal)
}

export function postJson<T = void>(
  url: string,
  body?: unknown,
  signal?: AbortSignal,
): Promise<T> {
  return requestJson<T>(url, 'POST', body, signal)
}

export function putJson<T = void>(
  url: string,
  body?: unknown,
  signal?: AbortSignal,
): Promise<T> {
  return requestJson<T>(url, 'PUT', body, signal)
}

export function patchJson<T = void>(
  url: string,
  body?: unknown,
  signal?: AbortSignal,
): Promise<T> {
  return requestJson<T>(url, 'PATCH', body, signal)
}

export function deleteJson<T = void>(
  url: string,
  signal?: AbortSignal,
): Promise<T> {
  return requestJson<T>(url, 'DELETE', undefined, signal)
}
