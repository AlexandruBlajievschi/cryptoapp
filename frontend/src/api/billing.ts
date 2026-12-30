import { antiforgeryHeaders } from './auth'
import { getJson, postJson } from '../lib/http'

type Entitlements =
  | {
      plan: 'Free'
      canManageBilling: boolean
      isPremium: false
      currentPeriodEndUtc: null
      cancelAtPeriodEnd: false
    }
  | {
      plan: 'Premium'
      canManageBilling: boolean
      isPremium: true
      currentPeriodEndUtc: string
      cancelAtPeriodEnd: boolean
    }

export async function getEntitlements(signal: AbortSignal) {
  const { data } = await getJson<{ data: Entitlements }>(
    '/api/billing/entitlements',
    signal,
  )
  if (typeof data?.canManageBilling !== 'boolean')
    throw new Error('Invalid billing eligibility')
  if (
    data?.plan === 'Free' &&
    data.isPremium === false &&
    data.currentPeriodEndUtc === null &&
    data.cancelAtPeriodEnd === false
  )
    return data
  if (
    data?.plan === 'Premium' &&
    data.isPremium === true &&
    typeof data.cancelAtPeriodEnd === 'boolean' &&
    typeof data.currentPeriodEndUtc === 'string' &&
    Date.parse(data.currentPeriodEndUtc) > Date.now()
  )
    return data
  throw new Error('Invalid or expired subscription details')
}

export async function startCheckout() {
  const { data } = await postJson<{ data: { checkoutUrl: string } }>(
    '/api/billing/checkout',
    undefined,
    undefined,
    await antiforgeryHeaders(),
  )
  const url = new URL(data.checkoutUrl)
  if (
    url.origin !== 'https://checkout.stripe.com' ||
    url.username ||
    url.password
  )
    throw new Error('Invalid Checkout destination')
  return url.href
}

export async function startPortal() {
  const { data } = await postJson<{ data: { portalUrl: string } }>(
    '/api/billing/portal-session',
    undefined,
    undefined,
    await antiforgeryHeaders(),
  )
  const url = new URL(data.portalUrl)
  if (
    url.origin !== 'https://billing.stripe.com' ||
    url.username ||
    url.password ||
    !url.pathname.startsWith('/p/session')
  )
    throw new Error('Invalid billing destination')
  return url.href
}
