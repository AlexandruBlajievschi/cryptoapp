import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  freePlan as free,
  jsonResponse,
  mockFetch,
  pendingResponse,
} from '../support/api'
import { renderPage } from '../support/renderPage'

const account = () => screen.getByRole('link', { name: 'Account' })
const premium = {
  plan: 'Premium',
  canManageBilling: true,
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
    if (
      url === '/api/billing/checkout' ||
      url === '/api/billing/portal-session'
    )
      return post(init)
    return Promise.resolve(jsonResponse({}, 404))
  })
  return post
}

function premiumCard() {
  return within(screen.getByRole('article', { name: 'Premium plan' }))
}

describe('Premium plans', () => {
  it('clears the crown when switching accounts outside the Premium page', async () => {
    const pending = pendingResponse()
    signedIn(
      undefined,
      vi
        .fn(() => pending.response)
        .mockResolvedValueOnce(jsonResponse({ data: premium })),
    )
    const { queryClient } = await renderPage('/account')
    await waitFor(() =>
      expect(account()).toHaveAccessibleDescription('Premium'),
    )
    act(() => {
      queryClient.setQueryData(['session'], {
        id: 'bob',
        email: 'bob@example.test',
      })
    })
    await waitFor(() =>
      expect(account()).not.toHaveAttribute('aria-description'),
    )
    expect(account()).toHaveAttribute('href', '/account')
    pending.finish(jsonResponse({ data: free }))
    await waitFor(() => expect(queryClient.isFetching()).toBe(0))
    expect(account()).not.toHaveAccessibleDescription('Premium')
  })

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
    expect(premiumList.getAllByLabelText('Included')).toHaveLength(11)
    for (const feature of [
      'Lessons',
      'Quizzes',
      'Saved progress',
      'Simulated trading',
    ]) {
      expect(freeList.getByText(feature)).toBeVisible()
      expect(premiumList.getByText(feature)).toBeVisible()
    }
    expect(screen.queryByText(/Both plans include/)).toBeNull()
    expect(freeList.getByText(/CSV export/)).toBeVisible()
    expect(premiumList.getByText(/CSV export/)).toBeVisible()
    expect(fetch).not.toHaveBeenCalled()
  })

  it('keeps the Premium badge until a scheduled cancellation takes effect', async () => {
    const pending = pendingResponse()
    signedIn(undefined, () => pending.response)
    await renderPage('/premium')
    expect(await screen.findByLabelText('Checking subscription')).toBeVisible()
    expect(account()).not.toHaveAccessibleDescription('Premium')
    expect(screen.queryByText('Current plan')).toBeNull()
    expect(screen.queryByText('Upgrade to Premium')).toBeNull()
    pending.finish(
      jsonResponse({ data: { ...premium, cancelAtPeriodEnd: true } }),
    )
    await screen.findByText('Current plan')
    expect(account()).toHaveAccessibleDescription('Premium')
    expect(premiumCard().getByText('Current plan')).toBeVisible()
    expect(screen.getByText(/Access ends on 24 December 2099/)).toBeVisible()
    expect(screen.queryByText('Upgrade to Premium')).toBeNull()
  })

  it('keeps the verified display during refresh and failure until retry confirms Free', async () => {
    const pending = pendingResponse()
    const load = vi
      .fn(async () => jsonResponse({ data: free }))
      .mockResolvedValueOnce(jsonResponse({ data: premium }))
      .mockReturnValueOnce(pending.response)
    signedIn(undefined, load)
    const { user, queryClient } = await renderPage('/premium')
    await screen.findByText('Current plan')
    expect(premiumCard().getByText('Current plan')).toBeVisible()
    void queryClient.invalidateQueries({ queryKey: ['entitlements'] })
    await waitFor(() => expect(load).toHaveBeenCalledTimes(2))
    expect(account()).toHaveAccessibleDescription('Premium')
    expect(premiumCard().getByText('Current plan')).toBeVisible()
    pending.finish(jsonResponse({}, 503))
    const retry = await screen.findByText('Retry subscription check')
    expect(account()).toHaveAttribute('href', '/account')
    expect(account()).toHaveAccessibleDescription('Premium')
    expect(premiumCard().getByText('Current plan')).toBeVisible()
    await user.click(retry)
    expect(await screen.findByText('Upgrade to Premium')).toBeVisible()
    expect(account()).not.toHaveAccessibleDescription('Premium')
  })

  it.each(['/premium', '/premium?checkout=success'])(
    'ignores a previous account response after switching accounts on %s',
    async (path) => {
      const pending = pendingResponse()
      const load = vi
        .fn(async () => jsonResponse({ data: free }))
        .mockReturnValueOnce(pending.response)
      signedIn(undefined, load)
      const { queryClient } = await renderPage(path)
      await screen.findByLabelText(
        /Checking subscription|Confirming your Premium subscription/,
      )
      act(() => {
        queryClient.setQueryData(['session'], {
          id: 'bob',
          email: 'bob@example.test',
        })
      })
      expect(await screen.findByText('Upgrade to Premium')).toBeVisible()
      await act(async () => pending.finish(jsonResponse({ data: premium })))
      expect(account()).not.toHaveAccessibleDescription('Premium')
      expect(premiumCard().queryByText('Current plan')).toBeNull()
      expect(screen.getByText('Upgrade to Premium')).toBeVisible()
    },
  )

  it.each([
    { ...premium, currentPeriodEndUtc: '2020-01-01T00:00:00Z' },
    { ...premium, isPremium: false },
    { ...free, canManageBilling: 'true' },
  ])('rejects expired or inconsistent access %#', async (data) => {
    signedIn(undefined, async () => jsonResponse({ data }))
    await renderPage('/premium')
    expect(await screen.findByText('Retry subscription check')).toBeVisible()
    expect(screen.queryByText('Current plan')).toBeNull()
    expect(screen.queryByText('Upgrade to Premium')).toBeNull()
  })
})

describe('Premium checkout', () => {
  it('preserves Premium on cancellation without starting Checkout', async () => {
    const post = signedIn(undefined, async () =>
      jsonResponse({ data: premium }),
    )
    await renderPage('/premium?checkout=cancel')
    await screen.findByText('Current plan')
    expect(premiumCard().getByText('Current plan')).toBeVisible()
    expect(screen.getByText(/Checkout canceled/)).toBeVisible()
    expect(post).not.toHaveBeenCalled()
  })
  it('keeps guests signed out even on the success return URL', async () => {
    mockFetch()
    await renderPage('/premium?checkout=success')
    expect(
      await screen.findByRole('button', { name: 'Sign in to upgrade' }),
    ).toBeVisible()
    expect(premiumCard().queryByText('Current plan')).toBeNull()
  })

  it.each(['/premium', '/premium?checkout=success'])(
    'shows renewal and billing controls for subscribers on %s',
    async (path) => {
      signedIn(undefined, async () => jsonResponse({ data: premium }))
      await renderPage(path)
      await screen.findByText('Current plan')
      expect(premiumCard().getByText('Current plan')).toBeVisible()
      expect(
        premiumCard().getByText(
          'Stripe Checkout uses test cards only. No real money is charged.',
        ),
      ).toBeVisible()
      expect(
        premiumCard().getByRole('button', { name: 'Manage subscription' }),
      ).toBeVisible()
      expect(screen.getByText(/Renews on/)).toBeVisible()
      expect(
        screen.queryByText(/Premium is active|Welcome back from Checkout/),
      ).toBeNull()
    },
  )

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
    expect(post).not.toHaveBeenCalled()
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
    await waitFor(() => expect(load).toHaveBeenCalledTimes(2))
    expect(screen.getByText('Current plan')).toBeVisible()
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

  it('offers payment recovery on Free and rejects unsafe portal URLs', async () => {
    const post = signedIn(
      Promise.resolve(
        jsonResponse({
          data: {
            portalUrl: 'https://billing.stripe.com.example.test/p/session/test',
          },
        }),
      ),
      async () => jsonResponse({ data: { ...free, canManageBilling: true } }),
    )
    const { user } = await renderPage('/premium')
    const manage = await screen.findByRole('button', {
      name: 'Manage subscription',
    })
    expect(screen.queryByText('Upgrade to Premium')).toBeNull()
    await user.click(manage)
    expect(
      await screen.findByText(/Unable to open subscription management/),
    ).toBeVisible()
    expect(manage).toBeEnabled()
    expect(post).toHaveBeenCalledTimes(1)
    expect(account()).not.toHaveAccessibleDescription('Premium')
  })

  it('discards a pending portal redirect after an account switch', async () => {
    const pending = pendingResponse()
    const post = signedIn(
      pending.response,
      vi
        .fn(async () => jsonResponse({ data: free }))
        .mockResolvedValueOnce(jsonResponse({ data: premium })),
    )
    const { user, queryClient } = await renderPage('/premium')
    const assign = vi.fn()
    vi.stubGlobal('location', { ...window.location, assign })
    const button = await screen.findByRole('button', {
      name: 'Manage subscription',
    })
    await user.click(button)
    await waitFor(() => expect(button).toBeDisabled())
    expect(post).toHaveBeenCalledTimes(1)
    act(() => {
      queryClient.setQueryData(['session'], {
        id: 'bob',
        email: 'bob@example.test',
      })
    })
    await screen.findByText('Upgrade to Premium')
    pending.finish(
      jsonResponse({
        data: { portalUrl: 'https://billing.stripe.com/p/session/test' },
      }),
    )
    await waitFor(() => expect(queryClient.isMutating()).toBe(0))
    expect(assign).not.toHaveBeenCalled()
  })

  it('refreshes after a delayed cancellation and restores renewal after reversal', async () => {
    const load = vi
      .fn(async () => jsonResponse({ data: premium }))
      .mockResolvedValueOnce(jsonResponse({ data: premium }))
      .mockResolvedValueOnce(
        jsonResponse({ data: { ...premium, cancelAtPeriodEnd: true } }),
      )
    signedIn(undefined, load)
    const { user } = await renderPage('/premium?portal=return')
    await screen.findByText(/Renews on/)
    expect(load).toHaveBeenCalledTimes(1)
    await user.click(screen.getByText('Refresh subscription'))
    await screen.findByText(/Access ends on/)
    await user.click(screen.getByText('Refresh subscription'))
    await screen.findByText(/Renews on/)
    expect(load).toHaveBeenCalledTimes(3)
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

describe('Subscription timing', () => {
  const pendingLabel = 'Confirming your Premium subscription'
  const advance = async (ms: number) => {
    await act(async () => {
      await vi.advanceTimersByTimeAsync(ms)
    })
  }
  async function start(
    load: () => Promise<Response>,
    path = '/premium?checkout=success',
  ) {
    vi.useFakeTimers()
    const post = signedIn(undefined, load)
    const page = await renderPage(path)
    await advance(10)
    await advance(10)
    return { ...page, post }
  }
  afterEach(() => {
    vi.useRealTimers()
  })

  it('checks a portal return once without polling or granting Premium', async () => {
    const load = vi.fn(async () => jsonResponse({ data: free }))
    const { post } = await start(load, '/premium?portal=return')
    await advance(300_000)
    expect(load).toHaveBeenCalledTimes(1)
    expect(post).not.toHaveBeenCalled()
    expect(screen.getByText('Upgrade to Premium')).toBeVisible()
    expect(screen.queryByText('Manage subscription')).toBeNull()
  })

  it.each([free, premium])(
    'does not poll $plan during five idle minutes',
    async (plan) => {
      const load = vi.fn(async () => jsonResponse({ data: plan }))
      await start(load, '/premium')
      await advance(300_000)
      expect(load).toHaveBeenCalledTimes(1)
      expect(screen.getByText('Current plan')).toBeVisible()
    },
  )

  it('waits for reconnect to refresh a stale session after navigation', async () => {
    vi.useFakeTimers()
    const me = vi.fn(async () =>
      jsonResponse({ data: { id: 'alice', email: 'alice@example.test' } }),
    )
    const plan = vi.fn(async () => jsonResponse({ data: premium }))
    vi.stubGlobal('fetch', (url: string) => (url === '/api/me' ? me() : plan()))
    const { router } = await renderPage('/premium')
    await advance(20)
    await advance(301_000)
    await act(async () => {
      await router.navigate({ to: '/account' })
    })
    await advance(20)
    expect(me).toHaveBeenCalledTimes(1)
    window.dispatchEvent(new Event('offline'))
    window.dispatchEvent(new Event('online'))
    await advance(20)
    expect(me).toHaveBeenCalledTimes(2)
    expect(plan).toHaveBeenCalledTimes(1)
    expect(account()).toHaveAccessibleDescription('Premium')
  })

  it('removes expired Premium while checking once for renewal', async () => {
    const pending = pendingResponse()
    const expiring = {
      ...premium,
      currentPeriodEndUtc: new Date(Date.now() + 5000).toISOString(),
    }
    const load = vi
      .fn(() => pending.response)
      .mockResolvedValueOnce(jsonResponse({ data: expiring }))
    await start(load, '/premium')
    expect(account()).toHaveAccessibleDescription('Premium')
    await advance(5100)
    expect(account()).not.toHaveAccessibleDescription('Premium')
    pending.finish(jsonResponse({ data: premium }))
    await advance(20)
    expect(account()).toHaveAccessibleDescription('Premium')
    await advance(65_000)
    expect(load).toHaveBeenCalledTimes(2)
  })

  it('stays expired after a failed renewal check until manual retry', async () => {
    const expiring = {
      ...premium,
      currentPeriodEndUtc: new Date(Date.now() + 5000).toISOString(),
    }
    const load = vi
      .fn(async () => jsonResponse({ data: free }))
      .mockResolvedValueOnce(jsonResponse({ data: expiring }))
      .mockResolvedValueOnce(jsonResponse({}, 503))
    await start(load, '/premium')
    await advance(5100)
    await advance(65_000)
    expect(load).toHaveBeenCalledTimes(2)
    expect(account()).not.toHaveAccessibleDescription('Premium')
    expect(screen.queryByText('Current plan')).toBeNull()
    fireEvent.click(screen.getByText('Retry subscription check'))
    await advance(20)
    expect(screen.getByText('Upgrade to Premium')).toBeEnabled()
    expect(load).toHaveBeenCalledTimes(3)
  })

  it('waits two seconds for the webhook and stops polling once verified', async () => {
    const load = vi
      .fn(async () => jsonResponse({ data: premium }))
      .mockResolvedValueOnce(jsonResponse({ data: free }))
    const { post } = await start(load)
    expect(screen.getByLabelText(pendingLabel)).toBeVisible()
    expect(screen.queryByText('Current plan')).toBeNull()
    expect(screen.queryByText('Upgrade to Premium')).toBeNull()
    await advance(1979)
    expect(load).toHaveBeenCalledTimes(1)
    await advance(30)
    expect(account()).toHaveAccessibleDescription('Premium')
    expect(premiumCard().getByText('Current plan')).toBeVisible()
    await advance(31_000)
    expect(load).toHaveBeenCalledTimes(2)
    expect(post).not.toHaveBeenCalled()
  })

  it('stops after 30 seconds of Free responses and restarts only on request', async () => {
    const load = vi.fn(async () => jsonResponse({ data: free }))
    const { post } = await start(load)
    await advance(29_900)
    expect(screen.getByLabelText(pendingLabel)).toBeVisible()
    expect(load).toHaveBeenCalledTimes(15)
    await advance(100)
    const retry = screen.getByText('Check again')
    await advance(65_000)
    expect(account()).not.toHaveAccessibleDescription('Premium')
    expect(load).toHaveBeenCalledTimes(15)
    expect(screen.queryByText('Upgrade to Premium')).toBeNull()
    fireEvent.click(retry)
    await advance(10)
    expect(load).toHaveBeenCalledTimes(16)
    expect(screen.getByLabelText(pendingLabel)).toBeVisible()
    load.mockResolvedValueOnce(jsonResponse({ data: premium }))
    await advance(2010)
    expect(premiumCard().getByText('Current plan')).toBeVisible()
    expect(post).not.toHaveBeenCalled()
  })

  it('does not overlap slow checks or accept a late result after timeout', async () => {
    const pending = pendingResponse()
    const load = vi.fn(() => pending.response)
    await start(load)
    await advance(30_100)
    pending.finish(jsonResponse({ data: premium }))
    await advance(10)
    expect(load).toHaveBeenCalledTimes(1)
    expect(screen.getByText('Check again')).toBeVisible()
    expect(premiumCard().queryByText('Current plan')).toBeNull()
  })

  it('recovers from a failed poll with a manual check', async () => {
    const load = vi
      .fn(async () => jsonResponse({ data: premium }))
      .mockResolvedValueOnce(jsonResponse({ data: free }))
      .mockResolvedValueOnce(jsonResponse({}, 503))
    await start(load)
    await advance(5000)
    expect(load).toHaveBeenCalledTimes(2)
    fireEvent.click(screen.getByText('Retry subscription check'))
    await advance(10)
    expect(premiumCard().getByText('Current plan')).toBeVisible()
  })

  it('stops checking private data when the session ends', async () => {
    const load = vi.fn(async () => jsonResponse({ data: free }))
    const { queryClient } = await start(load)
    act(() => {
      queryClient.setQueryData(['session'], null)
    })
    await advance(10)
    await advance(5000)
    expect(screen.getByText('Sign in to upgrade')).toBeVisible()
    expect(load).toHaveBeenCalledTimes(1)
  })

  it('stops polling when leaving the return URL', async () => {
    const load = vi.fn(async () => jsonResponse({ data: free }))
    const { router } = await start(load)
    await act(async () => {
      await router.navigate({ to: '/premium' })
    })
    await advance(10)
    expect(screen.getByText('Upgrade to Premium')).toBeVisible()
    await advance(5000)
    expect(load).toHaveBeenCalledTimes(1)
  })
})
