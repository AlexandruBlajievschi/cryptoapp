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
  pending.finish(jsonResponse({}, 503))
  await act(() => refresh)
  expect(await screen.findByText('+10.00%')).toBeVisible()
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
