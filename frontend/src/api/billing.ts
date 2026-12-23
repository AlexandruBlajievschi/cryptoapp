import { antiforgeryHeaders } from './auth'
import { postJson } from '../lib/http'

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
