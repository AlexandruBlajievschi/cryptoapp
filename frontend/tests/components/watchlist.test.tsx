import { act, screen, waitFor } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import { sessionKey } from '../../src/lib/useSession'
import { freePlan, jsonResponse, pendingResponse } from '../support/api'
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
    failList: false,
    failQuote: false,
    failSnapshot: false,
    failSave: 0,
    requests: [] as string[],
  }
  vi.stubGlobal('fetch', async (url: string, init: RequestInit) => {
    state.requests.push(init.method + ' ' + url)
    if (url === '/api/billing/entitlements')
      return jsonResponse({ data: freePlan })
    if (url === '/api/me')
      return state.account
        ? jsonResponse({ data: { id: state.account } })
        : jsonResponse({}, 401)
    if (url === '/api/watchlists')
      return state.failList ? jsonResponse({}, 503) : list(state.coinIds)
    if (url === '/api/auth/antiforgery')
      return jsonResponse({
        data: { headerName: 'X-Test', requestToken: 'token' },
      })
    if (url === '/api/market/coins?limit=50')
      return state.failSnapshot
        ? jsonResponse({}, 503)
        : jsonResponse({ data: [bitcoin] })
    if (url === '/api/market/coins/1') return jsonResponse({ data: bitcoin })
    if (url === '/api/market/coins/2')
      return state.failQuote
        ? jsonResponse({}, 503)
        : jsonResponse({ data: litecoin })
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

it('uses a single listing for known coins and retries only missing detail quotes after a failure', async () => {
  const state = arrange([1, 2])
  state.failQuote = true
  const { user } = await renderPage('/watchlist')
  expect(await screen.findByText('$60,000.50')).toBeVisible()
  expect(await screen.findByText('Quote unavailable')).toBeVisible()
  expect(
    screen.getByRole('button', { name: 'Remove Coin #2 from watchlist' }),
  ).toBeEnabled()
  expect(state.requests).not.toContain('GET /api/market/coins/1')
  state.failQuote = false
  expect(screen.queryByRole('button', { name: 'Refresh prices' })).toBeNull()
  await user.click(screen.getByRole('button', { name: 'Try again' }))
  expect(
    state.requests.filter((call) => call.endsWith('coins?limit=50')),
  ).toHaveLength(1)
  expect(await screen.findByRole('link', { name: 'Litecoin' })).toBeVisible()
  expect(
    state.requests.filter((call) => call.endsWith('coins/2')),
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
    expect(queryClient.getQueryData(['watchlist', 'A'])).toBeUndefined(),
  )
  state.account = null
  await act(async () => {
    await queryClient.invalidateQueries({ queryKey: sessionKey })
  })
  expect(await screen.findByText('Sign in to view watchlist')).toBeVisible()
  await waitFor(() =>
    expect(queryClient.getQueryData(['watchlist', 'B'])).toBeUndefined(),
  )
})

it('waits for membership before offering a save and keeps removal available at capacity', async () => {
  const pending = pendingResponse()
  vi.stubGlobal('fetch', async (url: string) => {
    if (url === '/api/billing/entitlements')
      return jsonResponse({ data: freePlan })
    if (url === '/api/me') return jsonResponse({ data: { id: 'A' } })
    if (url === '/api/market/coins/1') return jsonResponse({ data: bitcoin })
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
