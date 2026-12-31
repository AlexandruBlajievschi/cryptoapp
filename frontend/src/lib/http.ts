export class HttpError extends Error {
  readonly status: number

  readonly errors?: Record<string, string[]>

  constructor(status: number, errors?: Record<string, string[]>) {
    super(`Request failed (HTTP ${status}).`)
    this.name = 'HttpError'
    this.status = status
    this.errors = errors
  }
}

async function request(
  url: string,
  method: string,
  body?: unknown,
  signal?: AbortSignal,
  extraHeaders?: Record<string, string>,
): Promise<Response> {
  const timeoutSignal = AbortSignal.timeout(15_000)
  const headers: Record<string, string> = {
    Accept: 'application/json',
    ...extraHeaders,
  }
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
    const problem =
      response.status === 400 ? await response.json().catch(() => null) : null
    throw new HttpError(response.status, problem?.errors)
  }

  return response
}

async function requestJson<T>(...args: Parameters<typeof request>): Promise<T> {
  const response = await request(...args)
  return readJson<T>(response)
}

export async function getJsonWithHeaders<T>(url: string, signal?: AbortSignal) {
  const response = await request(url, 'GET', undefined, signal)
  return { body: await readJson<T>(response), headers: response.headers }
}

async function readJson<T>(response: Response): Promise<T> {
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
  headers?: Record<string, string>,
): Promise<T> {
  return requestJson<T>(url, 'POST', body, signal, headers)
}

export function putJson<T = void>(
  url: string,
  body?: unknown,
  signal?: AbortSignal,
  headers?: Record<string, string>,
): Promise<T> {
  return requestJson<T>(url, 'PUT', body, signal, headers)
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
  headers?: Record<string, string>,
): Promise<T> {
  return requestJson<T>(url, 'DELETE', undefined, signal, headers)
}
