import { act, screen, waitFor, within } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import { sessionKey } from '../../src/lib/useSession'
import { freePlan, jsonResponse, pendingResponse } from '../support/api'
import { renderPage } from '../support/renderPage'

const trade = {
  id: 1,
  cmcCoinId: 5426,
  coinName: 'Solana',
  coinSymbol: 'SOL',
  side: 'BUY',
  quantity: 0.1,
  unitPriceUsd: 20000,
  totalUsd: 2000,
  occurredAtUtc: '2026-12-22T11:00:00Z',
}
const premiumPlan = {
  ...freePlan,
  plan: 'Premium',
  isPremium: true,
  currentPeriodEndUtc: '2099-01-01T00:00:00Z',
}
const holding = {
  cmcCoinId: 1,
  name: 'Bitcoin',
  symbol: 'BTC',
  quantity: 2,
  averageBuyPriceUsd: 50,
  currentPriceUsd: 55,
  currentValueUsd: 110,
  unrealizedPnlPercent: 10,
  costBasisUsd: 100,
  allocationPercent: 100,
  unrealizedPnlUsd: 10,
}
const analytics = {
  totalCostBasisUsd: 100,
  totalUnrealizedPnlUsd: 10,
  totalValueUsd: 110,
  isValuationComplete: true,
  holdings: [holding],
}

function arrange() {
  const state = {
    plan: async () => jsonResponse({ data: freePlan }),
    csv: async () =>
      new Response('TransactionId\r\n1\r\n', {
        headers: { 'Content-Type': 'text/csv' },
      }),
    portfolio: undefined as (() => Promise<Response>) | undefined,
    guest: false,
    historyError: false,
    holdingsError: false,
    requests: [] as string[],
    holdings: [] as unknown[],
    trades: [trade],
  }
  vi.stubGlobal('fetch', async (url: string) => {
    state.requests.push(url)
    if (url === '/api/portfolio/export.csv') return state.csv()
    if (url === '/api/billing/entitlements') return state.plan()
    if (url === '/api/me')
      return state.guest
        ? jsonResponse({}, 401)
        : jsonResponse({ data: { id: 'A' } })
    if (url === '/api/portfolio' && state.portfolio) return state.portfolio()
    if (url === '/api/portfolio')
      return state.holdingsError
        ? jsonResponse({}, 503)
        : jsonResponse({
            data: {
              holdings: state.holdings,
              isValuationComplete: !state.holdings.length,
              totalValueUsd: state.holdings.length ? null : 0,
            },
          })
    if (url.startsWith('/api/portfolio/transactions?'))
      return state.historyError
        ? jsonResponse({}, 500)
        : jsonResponse({
            data: { page: 1, hasNext: false, items: state.trades },
          })
    throw Error('Unexpected request')
  })
  return state
}

function arrangeDownload() {
  const click = vi
    .spyOn(HTMLAnchorElement.prototype, 'click')
    .mockImplementation(() => {})
  const release = vi.fn()
  vi.stubGlobal(
    'URL',
    class extends URL {
      static createObjectURL = vi.fn(() => 'blob:history')
      static revokeObjectURL = release
    },
  )
  return { state: arrangePremium(), click, release }
}

it('downloads once during a same-account refresh and releases the URL', async () => {
  const { state, click, release } = arrangeDownload()
  const pending = pendingResponse()
  const csv = state.csv
  state.csv = () => pending.response
  const { user, queryClient } = await renderPage('/portfolio')
  await user.dblClick(await screen.findByText('Export CSV'))
  expect(screen.getByRole('button', { name: /Exporting/ })).toBeDisabled()
  await act(() => queryClient.invalidateQueries({ queryKey: ['entitlements'] }))
  pending.finish(await csv())
  await waitFor(() => expect(release).toHaveBeenCalledWith('blob:history'))
  expect(click).toHaveBeenCalledTimes(1)
  expect(state.requests.filter((url) => url.endsWith('.csv'))).toHaveLength(1)
})

it.each(['account switch', 'logout', 'downgrade', 'expired cookie'])(
  'discards the file after %s',
  async (change) => {
    const { state, click } = arrangeDownload()
    const pending = pendingResponse()
    const csv = state.csv
    state.csv = () => pending.response
    const { user, queryClient } = await renderPage('/portfolio')
    await user.click(await screen.findByText('Export CSV'))
    if (change === 'downgrade') {
      state.plan = async () => jsonResponse({ data: freePlan })
      await act(() =>
        queryClient.invalidateQueries({ queryKey: ['entitlements'] }),
      )
      await waitFor(() => expect(screen.queryByText('Cost basis')).toBeNull())
    } else if (change === 'expired cookie') {
      state.guest = true
    } else {
      await act(async () => {
        queryClient.setQueryData(
          sessionKey,
          change === 'logout' ? null : { id: 'B' },
        )
      })
      await waitFor(() => expect(screen.queryByText(/Exporting/)).toBeNull())
    }
    await act(async () => pending.finish(await csv()))
    await waitFor(() => expect(screen.queryByText(/Exporting/)).toBeNull())
    expect(click).not.toHaveBeenCalled()
  },
)

it('rechecks the plan once on denial without replaying export', async () => {
  const { state, click } = arrangeDownload()
  const { user } = await renderPage('/portfolio')
  const button = await screen.findByText('Export CSV')
  const pending = pendingResponse()
  const plan = vi.fn(() => pending.response)
  state.plan = plan
  state.csv = async () => jsonResponse({}, 403)
  await user.click(button)
  await screen.findByText(/CSV export requires/)
  await waitFor(() => expect(screen.queryByText('Cost basis')).toBeNull())
  expect(screen.queryByText('Export CSV')).toBeNull()
  pending.finish(jsonResponse({ data: freePlan }))
  await waitFor(() => expect(screen.queryByText(/Exporting/)).toBeNull())
  expect(plan).toHaveBeenCalledTimes(1)
  expect(screen.queryByText('Export CSV')).toBeNull()
  expect(state.requests.filter((url) => url.endsWith('.csv'))).toHaveLength(1)
  expect(click).not.toHaveBeenCalled()
})

it('shares a single session check for concurrent unauthorized portfolio reads', async () => {
  const pending = pendingResponse()
  const session = vi
    .fn(() => pending.response)
    .mockResolvedValueOnce(jsonResponse({ data: { id: 'A' } }))
  vi.stubGlobal('fetch', async (url: string) => {
    if (url === '/api/me') return session()
    if (url === '/api/billing/entitlements')
      return jsonResponse({ data: freePlan })
    return jsonResponse({}, 401)
  })
  await renderPage('/portfolio')
  await screen.findByText(/Could not load holdings/)
  await screen.findByText(/Could not load transaction history/)
  expect(session).toHaveBeenCalledTimes(2)
  pending.finish(jsonResponse({}, 401))
  await screen.findByText('Sign in to view portfolio')
})

it('returns to sign-in when export receives a 401', async () => {
  const { state, click } = arrangeDownload()
  const { user } = await renderPage('/portfolio')
  const button = await screen.findByText('Export CSV')
  state.guest = true
  state.csv = async () => jsonResponse({}, 401)
  await user.click(button)
  await screen.findByText('Sign in to view portfolio')
  expect(click).not.toHaveBeenCalled()
})

it('allows retry after a network failure without saving the failure', async () => {
  const { state, click } = arrangeDownload()
  const csv = state.csv
  state.csv = async () => {
    throw new TypeError('Offline')
  }
  const { user } = await renderPage('/portfolio')
  await user.click(await screen.findByText('Export CSV'))
  await screen.findByText(/Could not download/)
  expect(click).not.toHaveBeenCalled()
  state.csv = csv
  await user.click(screen.getByText('Try again'))
  await waitFor(() => expect(click).toHaveBeenCalledTimes(1))
  expect(screen.queryByText(/Could not download/)).toBeNull()
})

function arrangePremium(data: unknown = analytics) {
  const state = arrange()
  state.plan = async () => jsonResponse({ data: premiumPlan })
  state.portfolio = async () => jsonResponse({ data })
  return state
}

it('hides enriched data on downgrade and reloads it on upgrade without paging history', async () => {
  const state = arrangePremium()
  const { queryClient } = await renderPage('/portfolio')
  expect(await screen.findByText('Allocation 100.00%')).toBeVisible()
  expect(screen.getAllByText('+$10.00')).toHaveLength(2)
  state.plan = async () => jsonResponse({ data: freePlan })
  const plans = { queryKey: ['entitlements'] }
  await act(() => queryClient.invalidateQueries(plans))
  await waitFor(() => expect(screen.queryByText('Cost basis')).toBeNull())
  expect(await screen.findByText('$50.00')).toBeVisible()
  expect(screen.getByText('+10.00%')).toBeVisible()
  expect(screen.queryByText(/Allocation/)).toBeNull()
  expect(screen.queryByText('Export CSV')).toBeNull()
  expect(screen.queryByText('+$10.00')).toBeNull()
  state.plan = async () => jsonResponse({ data: premiumPlan })
  await act(() => queryClient.invalidateQueries(plans))
  expect(await screen.findByText('Allocation 100.00%')).toBeVisible()
  expect(state.requests.filter((url) => url === '/api/portfolio')).toHaveLength(
    3,
  )
  expect(
    state.requests.filter((url) => url.includes('transactions')),
  ).toHaveLength(1)
})

it('keeps basis when a quote is missing and distinguishes unavailable metrics from zero', async () => {
  arrangePremium({
    totalCostBasisUsd: 100,
    isValuationComplete: false,
    totalValueUsd: null,
    holdings: [
      {
        ...holding,
        currentPriceUsd: null,
        currentValueUsd: null,
        unrealizedPnlPercent: null,
        allocationPercent: undefined,
        unrealizedPnlUsd: undefined,
      },
    ],
  })
  await renderPage('/portfolio')
  expect(await screen.findByText('Basis $100.00')).toBeVisible()
  expect(screen.getByText('Allocation Unavailable')).toBeVisible()
  expect(screen.getByText('USD Unavailable')).toBeVisible()
  expect(screen.queryByText('$0.00')).toBeNull()
})

it('shows zero allocation for a worthless position and signs the portfolio loss', async () => {
  arrangePremium({
    ...analytics,
    totalCostBasisUsd: 200,
    totalUnrealizedPnlUsd: -90,
    holdings: [
      holding,
      {
        ...holding,
        cmcCoinId: 2,
        name: 'Litecoin',
        symbol: 'LTC',
        currentPriceUsd: 0,
        currentValueUsd: 0,
        allocationPercent: 0,
        unrealizedPnlPercent: -100,
        unrealizedPnlUsd: -100,
      },
    ],
  })
  await renderPage('/portfolio')
  expect(await screen.findByText('Allocation 0.00%')).toBeVisible()
  expect(screen.getByText('−$90.00')).toBeVisible()
  expect(screen.getByText('−$100.00')).toBeVisible()
})

it('shows zero totals for an empty Premium portfolio', async () => {
  arrangePremium({
    holdings: [],
    totalValueUsd: 0,
    isValuationComplete: true,
    totalCostBasisUsd: 0,
    totalUnrealizedPnlUsd: 0,
  })
  await renderPage('/portfolio')
  expect(await screen.findByText(/No open holdings/)).toBeVisible()
  expect(screen.getAllByText('$0.00')).toHaveLength(3)
})

it('hides analytics while checking a plan and keeps basic data after failure', async () => {
  const state = arrangePremium()
  const { queryClient } = await renderPage('/portfolio')
  await screen.findByText('Cost basis')
  const pending = pendingResponse()
  state.plan = () => pending.response
  const refresh = queryClient.invalidateQueries({ queryKey: ['entitlements'] })
  await waitFor(() => expect(screen.queryByText('Cost basis')).toBeNull())
  expect(screen.queryByText('Export CSV')).toBeNull()
  pending.finish(jsonResponse({}, 503))
  await act(() => refresh)
  expect(await screen.findByText('+10.00%')).toBeVisible()
  expect(screen.queryByText('Export CSV')).toBeNull()
  expect(screen.queryByText(/Allocation/)).toBeNull()
})

it('ignores a late portfolio response from a previous account', async () => {
  const state = arrangePremium()
  const pending = pendingResponse()
  state.portfolio = () => pending.response
  const { queryClient } = await renderPage('/portfolio')
  await waitFor(() => expect(state.requests).toContain('/api/portfolio'))
  state.portfolio = undefined
  state.plan = async () => jsonResponse({ data: freePlan })
  await act(async () => {
    queryClient.setQueryData(sessionKey, { id: 'B' })
  })
  await screen.findByText(/No open holdings/)
  await act(async () => {
    pending.finish(jsonResponse({ data: analytics }))
  })
  expect(screen.queryByText('Cost basis')).toBeNull()
  expect(screen.queryByText('Bitcoin')).toBeNull()
})

it('rejects invalid analytics and recovers on retry', async () => {
  const state = arrangePremium({
    ...analytics,
    holdings: [{ ...holding, allocationPercent: '100' }],
  })
  const { user } = await renderPage('/portfolio')
  await screen.findByText('Could not load holdings')
  state.portfolio = async () => jsonResponse({ data: analytics })
  await user.click(screen.getByRole('button', { name: 'Try again' }))
  expect(await screen.findByText('Allocation 100.00%')).toBeVisible()
})

it('keeps guest data private and shows the simulation notice', async () => {
  const state = arrange()
  state.guest = true
  await renderPage('/portfolio')
  expect(screen.queryByText('Export CSV')).toBeNull()
  expect(
    await screen.findByRole('button', { name: 'Sign in to view portfolio' }),
  ).toBeVisible()
  expect(
    screen.getByText('Virtual portfolio — no real assets or orders'),
  ).toBeVisible()
  expect(state.requests.every((url) => url === '/api/me')).toBe(true)
})

it('shows closed trades independently of holdings and clears them on logout', async () => {
  const state = arrange()
  state.holdingsError = true
  const { user, queryClient } = await renderPage('/portfolio')
  expect(await screen.findByText('BUY')).toBeVisible()
  expect(screen.getByRole('link', { name: 'Solana' })).toHaveAttribute(
    'href',
    '/coins/5426',
  )
  expect(screen.getByText('SOL')).toBeVisible()
  state.holdingsError = false
  await user.click(await screen.findByRole('button', { name: 'Try again' }))
  expect(await screen.findByText(/No open holdings/)).toBeVisible()
  expect(screen.getByText('$0.00')).toBeVisible()
  expect(
    state.requests.filter((url) => url.includes('transactions')),
  ).toHaveLength(1)
  await act(async () => {
    queryClient.setQueryData(sessionKey, null)
  })
  expect(
    await screen.findByRole('button', { name: 'Sign in to view portfolio' }),
  ).toBeVisible()
  expect(screen.queryByText('BUY')).toBeNull()
})

it('preserves quantity and average through missing quotes and retries history independently', async () => {
  const state = arrange()
  state.holdings = [
    {
      cmcCoinId: 5426,
      name: 'Solana',
      symbol: 'SOL',
      quantity: 0.0000000000000001,
      averageBuyPriceUsd: 345.67,
      currentPriceUsd: null,
      currentValueUsd: null,
      unrealizedPnlPercent: null,
    },
  ]
  state.historyError = true
  state.trades = []
  const { user } = await renderPage('/portfolio')
  const table = within(await screen.findByRole('table', { name: 'Holdings' }))
  expect(table.getByText('0.0000000000000001')).toBeVisible()
  expect(table.getByText('$345.67')).toBeVisible()
  expect(table.getByText('SOL')).toBeVisible()
  expect(screen.getByText('Some prices are unavailable')).toBeVisible()
  expect(screen.queryByText('$0.00')).toBeNull()
  state.historyError = false
  await user.click(await screen.findByRole('button', { name: 'Try again' }))
  expect(await screen.findByText('No transactions yet.')).toBeVisible()
  expect(state.requests.filter((url) => url === '/api/portfolio')).toHaveLength(
    1,
  )
})

it('loads history while waiting for the portfolio quote', async () => {
  const pending = pendingResponse()
  vi.stubGlobal('fetch', async (url: string) =>
    url === '/api/me'
      ? jsonResponse({ data: { id: 'A' } })
      : url === '/api/billing/entitlements'
        ? jsonResponse({ data: freePlan })
        : url === '/api/portfolio'
          ? pending.response
          : jsonResponse({ data: { page: 1, hasNext: false, items: [trade] } }),
  )
  await renderPage('/portfolio')
  expect(await screen.findByText('BUY')).toBeVisible()
  expect(screen.getByRole('status', { name: 'Loading holdings' })).toBeVisible()
  pending.finish(
    jsonResponse({
      data: { holdings: [], totalValueUsd: 0, isValuationComplete: true },
    }),
  )
  expect(await screen.findByText(/No open holdings/)).toBeVisible()
})
