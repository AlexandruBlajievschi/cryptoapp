import { act, screen, within } from '@testing-library/react'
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
function arrange() {
  const state = {
    guest: false,
    historyError: false,
    holdingsError: false,
    requests: [] as string[],
    holdings: [] as unknown[],
    trades: [trade],
  }
  vi.stubGlobal('fetch', async (url: string) => {
    state.requests.push(url)
    if (url === '/api/billing/entitlements')
      return jsonResponse({ data: freePlan })
    if (url === '/api/me')
      return state.guest
        ? jsonResponse({}, 401)
        : jsonResponse({ data: { id: 'A' } })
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
