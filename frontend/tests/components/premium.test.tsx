import { screen, waitFor } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { jsonResponse, mockFetch, pendingResponse } from '../support/api'
import { renderPage } from '../support/renderPage'

function signedIn(response: Promise<Response>) {
  const post = vi.fn<(init?: RequestInit) => Promise<Response>>(() => response)
  vi.stubGlobal('fetch', (url: string, init?: RequestInit) => {
    if (url === '/api/me')
      return Promise.resolve(
        jsonResponse({ data: { id: 'alice', email: 'alice@example.test' } }),
      )
    if (url === '/api/auth/antiforgery')
      return Promise.resolve(
        jsonResponse({
          data: {
            headerName: 'RequestVerificationToken',
            requestToken: 'token',
          },
        }),
      )
    if (url === '/api/billing/checkout') return post(init)
    return Promise.resolve(jsonResponse({}, 404))
  })
  return post
}

describe('Premium checkout', () => {
  it('keeps guests signed out even on the success return URL', async () => {
    mockFetch()
    await renderPage('/premium?checkout=success')
    expect(await screen.findByText(/does not confirm payment/)).toBeVisible()
    expect(
      await screen.findByRole('button', { name: 'Sign in to upgrade' }),
    ).toBeVisible()
  })

  it('sends a protected empty POST and navigates to hosted checkout once', async () => {
    const pending = pendingResponse()
    const post = signedIn(pending.response)
    const { user } = await renderPage('/premium?checkout=cancel')
    expect(await screen.findByText(/Checkout canceled/)).toBeVisible()
    const button = await screen.findByRole('button', {
      name: 'Upgrade to Premium',
    })
    await user.click(button)
    await waitFor(() => expect(button).toBeDisabled())
    expect(post).toHaveBeenCalledTimes(1)
    expect(post).toHaveBeenCalledWith(
      expect.objectContaining({
        method: 'POST',
        body: undefined,
        headers: expect.objectContaining({ RequestVerificationToken: 'token' }),
      }),
    )
    const assign = vi.fn()
    vi.stubGlobal('location', { ...window.location, assign })
    const checkoutUrl = 'https://checkout.stripe.com/c/pay/cs_test_example'
    pending.finish(jsonResponse({ data: { checkoutUrl } }))
    await waitFor(() => expect(assign).toHaveBeenCalledWith(checkoutUrl))
  })

  it('lets the user retry after a subscription conflict clears', async () => {
    const checkoutUrl = 'https://checkout.stripe.com/c/pay/cs_test_new'
    const post = signedIn(
      Promise.resolve(jsonResponse({ data: { checkoutUrl } })),
    )
    post.mockResolvedValueOnce(jsonResponse({}, 409))
    const { user } = await renderPage('/premium')
    const button = await screen.findByRole('button', {
      name: 'Upgrade to Premium',
    })
    await user.click(button)
    expect(await screen.findByText(/already have a subscription/)).toBeVisible()
    const assign = vi.fn()
    vi.stubGlobal('location', { ...window.location, assign })
    await user.click(button)
    await waitFor(() => expect(assign).toHaveBeenCalledWith(checkoutUrl))
    expect(post).toHaveBeenCalledTimes(2)
  })

  it('rejects an unexpected checkout destination and allows retry', async () => {
    signedIn(
      Promise.resolve(
        jsonResponse({ data: { checkoutUrl: 'https://example.test/' } }),
      ),
    )
    const { user } = await renderPage('/premium')
    const button = await screen.findByRole('button', {
      name: 'Upgrade to Premium',
    })
    await user.click(button)
    expect(await screen.findByText(/Unable to open Checkout/)).toBeVisible()
    expect(button).toBeEnabled()
  })
})
