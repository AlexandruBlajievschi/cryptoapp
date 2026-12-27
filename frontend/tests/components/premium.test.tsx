import { act, screen, waitFor, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { jsonResponse, mockFetch, pendingResponse } from '../support/api'
import { renderPage } from '../support/renderPage'

const free = {
  plan: 'Free',
  isPremium: false,
  currentPeriodEndUtc: null,
  cancelAtPeriodEnd: false,
}
const premium = {
  plan: 'Premium',
  isPremium: true,
  currentPeriodEndUtc: '2099-12-24T12:00:00Z',
  cancelAtPeriodEnd: false,
}

function signedIn(
  response = Promise.resolve(jsonResponse({})),
  loadPlan = async () => jsonResponse({ data: free }),
) {
  const post = vi.fn<(init?: RequestInit) => Promise<Response>>(() => response)
  vi.stubGlobal('fetch', (url: string, init?: RequestInit) => {
    if (url === '/api/me')
      return Promise.resolve(
        jsonResponse({ data: { id: 'alice', email: 'alice@example.test' } }),
      )
    if (url === '/api/billing/entitlements') return loadPlan()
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

describe('Premium plans', () => {
  it('lets guests compare limits without requesting private data', async () => {
    const fetch = mockFetch()
    await renderPage('/premium')
    expect(await screen.findByText(/1 watchlist with up to 10/)).toBeVisible()
    expect(screen.getByText(/5 watchlists with up to 50/)).toBeVisible()
    const freeList = within(screen.getByRole('list', { name: 'Free features' }))
    const premiumList = within(
      screen.getByRole('list', { name: 'Premium features' }),
    )
    expect(freeList.getAllByLabelText('Not included')).toHaveLength(4)
    expect(premiumList.getAllByLabelText('Included')).toHaveLength(7)
    expect(freeList.getByText(/CSV export/)).toBeVisible()
    expect(premiumList.getByText(/CSV export/)).toBeVisible()
    expect(fetch).not.toHaveBeenCalled()
  })

  it('waits for confirmation and explains scheduled cancellation', async () => {
    const pending = pendingResponse()
    signedIn(undefined, () => pending.response)
    await renderPage('/premium')
    expect(await screen.findByLabelText('Checking subscription')).toBeVisible()
    expect(screen.queryByText('Current plan')).toBeNull()
    expect(screen.queryByText('Upgrade to Premium')).toBeNull()
    pending.finish(
      jsonResponse({ data: { ...premium, cancelAtPeriodEnd: true } }),
    )
    expect(await screen.findByText(/Access ends on/)).toBeVisible()
    expect(screen.getByText(/2099/)).toHaveAttribute(
      'datetime',
      premium.currentPeriodEndUtc,
    )
    expect(screen.queryByText('Upgrade to Premium')).toBeNull()
  })

  it('hides an old plan during refresh and after failure, then recovers', async () => {
    const pending = pendingResponse()
    const load = vi
      .fn(async () => jsonResponse({ data: free }))
      .mockResolvedValueOnce(jsonResponse({ data: premium }))
      .mockReturnValueOnce(pending.response)
    signedIn(undefined, load)
    const { user, queryClient } = await renderPage('/premium')
    expect(await screen.findByText(/Renews on/)).toBeVisible()
    void queryClient.invalidateQueries({ queryKey: ['entitlements'] })
    expect(await screen.findByLabelText('Checking subscription')).toBeVisible()
    expect(screen.queryByText('Premium is active')).toBeNull()
    pending.finish(jsonResponse({}, 503))
    const retry = await screen.findByText('Retry subscription check')
    expect(screen.queryByText('Current plan')).toBeNull()
    await user.click(retry)
    expect(await screen.findByText('Upgrade to Premium')).toBeVisible()
  })

  it('ignores a previous account response after switching accounts', async () => {
    const pending = pendingResponse()
    const load = vi
      .fn(async () => jsonResponse({ data: free }))
      .mockReturnValueOnce(pending.response)
    signedIn(undefined, load)
    const { queryClient } = await renderPage('/premium')
    await screen.findByLabelText('Checking subscription')
    act(() => {
      queryClient.setQueryData(['session'], {
        id: 'bob',
        email: 'bob@example.test',
      })
    })
    expect(await screen.findByText('Upgrade to Premium')).toBeVisible()
    await act(async () => pending.finish(jsonResponse({ data: premium })))
    expect(screen.queryByText('Premium is active')).toBeNull()
    expect(screen.getByText('Upgrade to Premium')).toBeVisible()
  })

  it.each([
    { ...premium, currentPeriodEndUtc: '2020-01-01T00:00:00Z' },
    { ...premium, isPremium: false },
  ])('rejects expired or inconsistent access %#', async (data) => {
    signedIn(undefined, async () => jsonResponse({ data }))
    await renderPage('/premium')
    expect(await screen.findByText('Retry subscription check')).toBeVisible()
    expect(screen.queryByText('Current plan')).toBeNull()
    expect(screen.queryByText('Upgrade to Premium')).toBeNull()
  })
})

describe('Premium checkout', () => {
  it('keeps guests signed out even on the success return URL', async () => {
    mockFetch()
    await renderPage('/premium?checkout=success')
    expect(
      await screen.findByRole('button', { name: 'Sign in to upgrade' }),
    ).toBeVisible()
    expect(screen.queryByText('Premium is active')).toBeNull()
  })

  it('shows the confirmed plan without a Checkout disclaimer after payment', async () => {
    signedIn(undefined, async () => jsonResponse({ data: premium }))
    await renderPage('/premium?checkout=success')
    expect(await screen.findByText('Premium is active')).toBeVisible()
    expect(screen.queryByText(/Welcome back from Checkout/)).toBeNull()
  })

  it('sends a protected empty POST and navigates to hosted checkout once', async () => {
    const pending = pendingResponse()
    const refresh = pendingResponse()
    const load = vi
      .fn(() => refresh.response)
      .mockResolvedValueOnce(jsonResponse({ data: free }))
    const post = signedIn(pending.response, load)
    const { user, queryClient } = await renderPage('/premium?checkout=cancel')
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
    void queryClient.invalidateQueries({ queryKey: ['entitlements'] })
    await screen.findByLabelText('Checking subscription')
    refresh.finish(jsonResponse({ data: free }))
    expect(
      await screen.findByRole('button', { name: 'Upgrade to Premium' }),
    ).toBeDisabled()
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
