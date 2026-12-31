import { act, screen, waitFor, within } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import { sessionKey } from '../../src/lib/useSession'
import {
  freePlan,
  jsonResponse,
  marketResponse,
  pendingResponse,
} from '../support/api'
import { bitcoin, litecoin } from '../support/coins'
import { renderPage } from '../support/renderPage'

const list = (coinIds: number[]) =>
  jsonResponse({
    data: [
      { id: 7, name: 'My Watchlist', isDefault: true, coinIds, coinLimit: 10 },
    ],
  })

function arrange(coinIds: number[] = []) {
  const state = {
    account: 'A' as string | null,
    coinIds,
    premium: false,
    planError: false,
    planRequest: undefined as Promise<Response> | undefined,
    createError: 0,
    extra: [] as {
      id: number
      name: string
      coinIds: number[]
      isDefault: boolean
      coinLimit: number
    }[],
    failList: false,
    listing: [bitcoin],
    staleListing: false,
    staleDetail: false,
    failQuote: false,
    failSnapshot: false,
    failSave: 0,
    requests: [] as string[],
  }
  vi.stubGlobal('fetch', async (url: string, init: RequestInit) => {
    state.requests.push(init.method + ' ' + url)
    if (url === '/api/billing/entitlements' && state.planRequest)
      return state.planRequest
    if (url === '/api/billing/entitlements')
      return state.planError
        ? jsonResponse({}, 503)
        : jsonResponse({
            data: state.premium
              ? {
                  plan: 'Premium',
                  canManageBilling: true,
                  isPremium: true,
                  currentPeriodEndUtc: '2099-01-01T00:00:00Z',
                  cancelAtPeriodEnd: false,
                }
              : freePlan,
          })
    if (url === '/api/me')
      return state.account
        ? jsonResponse({ data: { id: state.account } })
        : jsonResponse({}, 401)
    if (url === '/api/watchlists') {
      if (init.method === 'POST') {
        expect(init.headers).toMatchObject({ 'X-Test': 'token' })
        if (state.createError) return jsonResponse({}, state.createError)
        const created = {
          id: 8,
          name: JSON.parse(String(init.body)).name,
          coinIds: [],
          coinLimit: 50,
          isDefault: false,
        }
        state.extra.push(created)
        return jsonResponse({ data: created }, 201)
      }
      if (state.failList) return jsonResponse({}, 503)
      if (state.premium)
        return jsonResponse({
          data: [
            {
              id: 7,
              name: 'My Watchlist',
              coinIds: state.coinIds,
              coinLimit: 50,
              isDefault: true,
            },
            ...state.extra,
          ],
        })
      return list(state.coinIds)
    }
    if (url === '/api/auth/antiforgery')
      return jsonResponse({
        data: { headerName: 'X-Test', requestToken: 'token' },
      })
    if (url === '/api/market/coins?limit=50&allowStale=true')
      return state.failSnapshot
        ? jsonResponse({}, 503)
        : marketResponse(state.listing, state.staleListing ? 'STALE' : 'HIT')
    if (url === '/api/market/coins/1?allowStale=true')
      return jsonResponse({ data: bitcoin })
    if (url === '/api/market/coins/2?allowStale=true')
      return state.failQuote
        ? jsonResponse({}, 503)
        : marketResponse(litecoin, state.staleDetail ? 'STALE' : 'HIT')
    if (url.startsWith('/api/watchlists/7/coins')) {
      expect(init.headers).toMatchObject({ 'X-Test': 'token' })
      if (state.failSave) return jsonResponse({}, state.failSave)
      if (init.method === 'POST') {
        const { cmcCoinId } = JSON.parse(String(init.body))
        state.coinIds = [...state.coinIds, cmcCoinId]
        return jsonResponse({ data: { cmcCoinId } }, 201)
      }
      if (init.method === 'DELETE') {
        state.coinIds = state.coinIds.filter((id) => !url.endsWith('/' + id))
        return new Response(null, { status: 204 })
      }
    }
    throw new Error(url)
  })
  return state
}

it('refreshes watchlists on focus only after one minute', async () => {
  const state = arrange()
  await renderPage('/watchlist')
  await screen.findByText('Your watchlist is empty')
  const reads = () =>
    state.requests.filter((call) => call === 'GET /api/watchlists')
  const start = Date.now()
  const clock = vi.spyOn(Date, 'now')
  try {
    clock.mockReturnValue(start + 50_000)
    await act(async () => {
      window.dispatchEvent(new Event('visibilitychange'))
    })
    expect(reads()).toHaveLength(1)
    clock.mockReturnValue(start + 61_000)
    await act(async () => {
      window.dispatchEvent(new Event('visibilitychange'))
    })
    await waitFor(() => expect(reads()).toHaveLength(2))
  } finally {
    clock.mockRestore()
  }
})

it('prompts guests without loading private lists or requesting quotes', async () => {
  const state = arrange()
  state.account = null
  await renderPage('/watchlist')
  expect(
    await screen.findByRole('button', { name: 'Sign in to view watchlist' }),
  ).toBeVisible()
  expect(state.requests.every((call) => call === 'GET /api/me')).toBe(true)
})

it('recovers a failed watchlist read and shows an empty list without market requests', async () => {
  const state = arrange()
  state.failList = true
  const { user } = await renderPage('/watchlist')
  const retry = await screen.findByRole('button', { name: 'Try again' })
  state.failList = false
  await user.click(retry)
  expect(await screen.findByText('Your watchlist is empty')).toBeVisible()
  expect(state.requests.some((call) => call.includes('/api/market'))).toBe(
    false,
  )
})

it('recovers a save failure and allows unsaving directly on the coin page', async () => {
  const state = arrange()
  state.failSave = 503
  const { user } = await renderPage('/coins/1')
  await user.click(
    await screen.findByRole('button', { name: 'Add to watchlist' }),
  )
  expect(await screen.findByText(/temporarily unavailable/)).toBeVisible()
  state.failSave = 0
  await user.click(screen.getByRole('button', { name: 'Add to watchlist' }))
  await user.click(
    await screen.findByRole('button', { name: 'Remove from watchlist' }),
  )
  expect(
    await screen.findByRole('button', { name: 'Add to watchlist' }),
  ).toBeVisible()
  expect(state.coinIds).toEqual([])
})

it('rechecks server membership after another tab takes the last slot', async () => {
  const state = arrange([2, 3, 4, 5, 6, 7, 8, 9, 10])
  const { user } = await renderPage('/coins/1')
  const save = await screen.findByRole('button', { name: 'Add to watchlist' })
  state.coinIds.push(11)
  state.failSave = 409
  await user.click(save)
  expect(await screen.findByText(/Watchlist full/)).toBeVisible()
  expect(screen.queryByRole('button', { name: 'Add to watchlist' })).toBeNull()
  expect(
    screen.getByRole('link', { name: 'Manage watchlist' }),
  ).toHaveAttribute('href', '/watchlist')
})

it.each([true, false])(
  'labels and retries only the stale source (stale listing %s)',
  async (staleListing) => {
    const state = arrange([1, 2])
    state.staleListing = staleListing
    state.staleDetail = !staleListing
    const { user } = await renderPage('/watchlist')
    await screen.findByText('Litecoin')
    const rows = screen
      .getAllByRole('listitem')
      .filter((row) => within(row).queryByText(/Bitcoin|Litecoin/))
    expect(
      within(rows[staleListing ? 0 : 1]).getByText('Stale price'),
    ).toBeVisible()
    expect(screen.getAllByText('Stale price')).toHaveLength(1)
    state.staleDetail = state.staleListing = false
    state.requests.length = 0
    await user.click(screen.getByRole('button', { name: 'Try again' }))
    await waitFor(() => expect(screen.queryByText('Stale price')).toBeNull())
    expect(
      state.requests.filter((call) => call.includes('/market/coins')),
    ).toEqual([
      staleListing
        ? 'GET /api/market/coins?limit=50&allowStale=true'
        : 'GET /api/market/coins/2?allowStale=true',
    ])
  },
)

it('ignores a stale listing when all saved quotes come from fresh details', async () => {
  const state = arrange([1, 2])
  state.listing = []
  state.staleListing = true
  await renderPage('/watchlist')
  expect(await screen.findByText('Bitcoin')).toBeVisible()
  expect(await screen.findByText('Litecoin')).toBeVisible()
  expect(screen.queryByText('Some prices are outdated')).toBeNull()
  expect(screen.queryByText('Stale price')).toBeNull()
})

it('shows stale listing prices alongside missing quotes', async () => {
  const state = arrange([1, 2])
  state.staleListing = state.failQuote = true
  await renderPage('/watchlist')
  expect(await screen.findByText('Quote unavailable')).toBeVisible()
  expect(screen.getByText('Stale price')).toBeVisible()
})

it('uses a single listing for known coins and retries only missing detail quotes after a failure', async () => {
  const state = arrange([1, 2])
  state.failQuote = true
  const { user } = await renderPage('/watchlist')
  expect(await screen.findByText('$60,000.50')).toBeVisible()
  expect(await screen.findByText('Quote unavailable')).toBeVisible()
  expect(
    screen.getByRole('button', { name: 'Remove Coin #2 from watchlist' }),
  ).toBeEnabled()
  expect(state.requests).not.toContain(
    'GET /api/market/coins/1?allowStale=true',
  )
  state.failQuote = false
  expect(screen.queryByRole('button', { name: 'Refresh prices' })).toBeNull()
  await user.click(screen.getByRole('button', { name: 'Try again' }))
  expect(
    state.requests.filter((call) =>
      call.endsWith('coins?limit=50&allowStale=true'),
    ),
  ).toHaveLength(1)
  expect(await screen.findByRole('link', { name: 'Litecoin' })).toBeVisible()
  expect(
    state.requests.filter((call) => call.endsWith('coins/2?allowStale=true')),
  ).toHaveLength(2)
})

it('retries a failed listing without sending a burst of detail requests', async () => {
  const state = arrange([1, 2])
  state.failSnapshot = true
  const { user } = await renderPage('/watchlist')
  expect(await screen.findByText('Could not load prices')).toBeVisible()
  expect(state.requests.some((url) => url.includes('/coins/'))).toBe(false)
  state.failSnapshot = false
  await user.click(screen.getByRole('button', { name: 'Try again' }))
  expect(await screen.findByText('Bitcoin')).toBeVisible()
  expect(await screen.findByText('Litecoin')).toBeVisible()
})

it('discards the previous account list on account changes and logout', async () => {
  const state = arrange([1])
  const { queryClient } = await renderPage('/watchlist')
  expect(await screen.findByText('Bitcoin')).toBeVisible()
  state.account = 'B'
  state.coinIds = []
  await act(async () => {
    await queryClient.invalidateQueries({ queryKey: sessionKey })
  })
  expect(await screen.findByText('Your watchlist is empty')).toBeVisible()
  expect(screen.queryByText('Bitcoin')).toBeNull()
  await waitFor(() =>
    expect(
      queryClient.getQueryData(['watchlist', 'A', 'Free']),
    ).toBeUndefined(),
  )
  state.account = null
  await act(async () => {
    await queryClient.invalidateQueries({ queryKey: sessionKey })
  })
  expect(await screen.findByText('Sign in to view watchlist')).toBeVisible()
  await waitFor(() =>
    expect(
      queryClient.getQueryData(['watchlist', 'B', 'Free']),
    ).toBeUndefined(),
  )
})

it('waits for membership before offering a save and keeps removal available at capacity', async () => {
  const pending = pendingResponse()
  vi.stubGlobal('fetch', async (url: string) => {
    if (url === '/api/billing/entitlements')
      return jsonResponse({ data: freePlan })
    if (url === '/api/me') return jsonResponse({ data: { id: 'A' } })
    if (url === '/api/market/coins/1?allowStale=true')
      return jsonResponse({ data: bitcoin })
    if (url === '/api/watchlists') return pending.response
    throw new Error(url)
  })
  await renderPage('/coins/1')
  expect(
    await screen.findByRole('status', { name: 'Checking watchlist' }),
  ).toBeVisible()
  expect(screen.queryByRole('button', { name: 'Add to watchlist' })).toBeNull()
  pending.finish(list([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]))
  expect(
    await screen.findByRole('button', { name: 'Remove from watchlist' }),
  ).toBeEnabled()
})

it('creates and selects a trimmed list and restores it after downgrade', async () => {
  const state = arrange([1])
  state.premium = true
  const { user, queryClient } = await renderPage('/watchlist')
  await user.click(await screen.findByRole('button', { name: 'New watchlist' }))
  const create = await screen.findByRole('button', { name: 'Create' })
  expect(create).toBeDisabled()
  await user.type(screen.getByLabelText(/Watchlist name/), '  Savings  ')
  await user.click(create)
  expect(await screen.findByRole('heading', { name: 'Savings' })).toBeVisible()
  expect(screen.getByText('Your watchlist is empty')).toBeVisible()
  async function switchPlan(premium: boolean) {
    state.premium = premium
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['entitlements'] })
    })
  }
  await switchPlan(false)
  expect(await screen.findByText('1 of 10 coins saved')).toBeVisible()
  expect(screen.queryByText('Savings')).toBeNull()
  await switchPlan(true)
  expect(await screen.findByRole('combobox')).toHaveValue('7')
  expect(screen.getByRole('option', { name: 'Savings' })).toBeInTheDocument()
})

it('allows removal above the Free limit and blocks additions until below ten', async () => {
  const state = arrange(Array.from({ length: 12 }, (_, i) => i + 1))
  const { user, queryClient } = await renderPage('/coins/1')
  await user.click(
    await screen.findByRole('button', { name: 'Remove from watchlist' }),
  )
  expect(await screen.findByText(/11\/10/)).toBeVisible()
  for (const count of [10, 9]) {
    state.coinIds = state.coinIds.slice(0, count)
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['watchlist'] })
    })
    if (count === 10) expect(await screen.findByText(/10\/10/)).toBeVisible()
  }
  expect(
    await screen.findByRole('button', { name: 'Add to watchlist' }),
  ).toBeEnabled()
})

it('keeps Premium controls hidden when verification fails and supports retry', async () => {
  const state = arrange()
  state.premium = true
  state.planError = true
  const { user } = await renderPage('/watchlist')
  const retry = await screen.findByRole('button', { name: 'Retry plan check' })
  expect(screen.queryByText('New watchlist')).toBeNull()
  state.planError = false
  await user.click(retry)
  expect(await screen.findByText('New watchlist')).toBeVisible()
})

it('reports a server conflict when another tab creates the fifth list', async () => {
  const state = arrange()
  state.premium = true
  state.createError = 409
  const { user } = await renderPage('/watchlist')
  await user.click(await screen.findByText('New watchlist'))
  await user.type(await screen.findByLabelText(/Watchlist name/), 'Savings')
  state.extra = Array.from({ length: 4 }, (_, i) => ({
    id: 8 + i,
    name: 'List ' + i,
    coinIds: [],
    isDefault: false,
    coinLimit: 50,
  }))
  await user.click(screen.getByRole('button', { name: 'Create' }))
  expect(await screen.findByText(/up to five watchlists/)).toBeVisible()
  expect(
    state.requests.filter((url) => url.endsWith('/entitlements')),
  ).toHaveLength(1)
  await user.click(screen.getByText('Cancel'))
  await waitFor(() =>
    expect(screen.getByText('New watchlist').closest('button')).toBeDisabled(),
  )
})

it('enforces Premium capacity independently for each list', async () => {
  const state = arrange([1])
  state.premium = true
  state.extra = [
    {
      id: 8,
      name: 'Other',
      coinIds: Array.from({ length: 50 }, (_, i) => i + 2),
      isDefault: false,
      coinLimit: 50,
    },
  ]
  const { user } = await renderPage('/coins/1')
  await user.selectOptions(await screen.findByRole('combobox'), '8')
  expect(await screen.findByText(/50\/50/)).toBeVisible()
  await user.selectOptions(screen.getByRole('combobox'), '7')
  expect(
    screen.getByRole('button', { name: 'Remove from watchlist' }),
  ).toBeEnabled()
})

it('never switches a coin action to the default list during a pending plan refresh', async () => {
  const state = arrange([1])
  state.premium = true
  state.extra = [
    { id: 8, name: 'Other', coinIds: [], isDefault: false, coinLimit: 50 },
  ]
  const { user, queryClient } = await renderPage('/coins/1')
  await user.selectOptions(await screen.findByRole('combobox'), '8')
  const pending = pendingResponse()
  state.planRequest = pending.response
  act(() => {
    void queryClient.invalidateQueries({ queryKey: ['entitlements'] })
  })
  expect(
    await screen.findByRole('status', { name: 'Checking watchlist' }),
  ).toBeVisible()
  expect(
    screen.queryByRole('button', { name: 'Remove from watchlist' }),
  ).toBeNull()
  pending.finish(
    jsonResponse({
      data: {
        canManageBilling: true,
        isPremium: true,
        plan: 'Premium',
        currentPeriodEndUtc: '2099-01-01T00:00:00Z',
        cancelAtPeriodEnd: false,
      },
    }),
  )
  expect(await screen.findByRole('combobox')).toHaveValue('8')
  expect(screen.getByRole('button', { name: 'Add to watchlist' })).toBeEnabled()
})

it('explains a denied creation after the server switches the account to Free', async () => {
  const state = arrange()
  state.premium = true
  state.createError = 403
  const { user } = await renderPage('/watchlist')
  await user.click(await screen.findByText('New watchlist'))
  await user.type(await screen.findByLabelText(/Watchlist name/), 'Research')
  state.premium = false
  await user.click(screen.getByRole('button', { name: 'Create' }))
  expect(await screen.findByText(/Premium access is required/)).toBeVisible()
  expect(
    state.requests.filter((url) => url.endsWith('/entitlements')),
  ).toHaveLength(2)
  expect(
    state.requests.filter((url) => url === 'POST /api/watchlists'),
  ).toHaveLength(1)
  expect(await screen.findByText('0 of 10 coins saved')).toBeVisible()
  expect(screen.queryByText('New watchlist')).toBeNull()
})
