import { getJson, HttpError, postJson } from '../lib/http'
import type {
  Account,
  Antiforgery,
  Credentials,
  LoginCredentials,
} from '../types/auth'

export async function getCurrentUser(signal?: AbortSignal) {
  try {
    const response = await getJson<{ data: Account }>('/api/me', signal)
    if (!response?.data?.id) throw new Error('Invalid account response')
    return response.data
  } catch (error) {
    if (error instanceof HttpError && error.status === 401) return null
    throw error
  }
}

export async function antiforgeryHeaders() {
  // A token belongs to the identity that requested it, which changes on login.
  const { data } = await getJson<{ data: Antiforgery }>('/api/auth/antiforgery')
  if (!data?.headerName || !data.requestToken) throw new Error('Missing token')
  return { [data.headerName]: data.requestToken }
}

async function postAuth(action: string, body?: Credentials) {
  return postJson(
    '/api/auth/' + action,
    body,
    undefined,
    await antiforgeryHeaders(),
  )
}

export function register(credentials: Credentials) {
  return postAuth('register', credentials)
}

export function login(credentials: LoginCredentials) {
  return postAuth('login', credentials)
}

export function logout() {
  return postAuth('logout')
}
