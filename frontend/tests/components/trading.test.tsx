import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import {
  freePlan,
  jsonResponse,
  marketResponse,
  pendingResponse,
} from '../support/api'
import { bitcoin } from '../support/coins'
import { renderPage } from '../support/renderPage'

const holding = {
  cmcCoinId: 1,
  name: 'Bitcoin',
  symbol: 'BTC',
  quantity: 1,
  averageBuyPriceUsd: 75,
  currentPriceUsd: 100,
  currentValueUsd: 100,
  unrealizedPnlPercent: 100 / 3,
  quoteTimestampUtc: '2026-12-22T12:00:00Z',
}

it('closes an open draft when the quote becomes stale and requires a fresh retry', async () => {
  let stale = false
  const posts: string[] = []
  vi.stubGlobal('fetch', async (url: string, init: RequestInit) => {
    if (init.method === 'POST') posts.push(url)
    if (url === '/api/me') return jsonResponse({ data: { id: 'A' } })
    if (url === '/api/billing/entitlements')
      return jsonResponse({ data: freePlan })
    if (url === '/api/watchlists') return jsonResponse({ data: [] })
    if (url === '/api/market/coins/1?allowStale=true')
      return marketResponse(bitcoin, stale ? 'STALE' : 'MISS')
    throw Error('Unexpected request ' + url)
  })
  const { user, queryClient } = await renderPage('/coins/1')
  const buy = () => screen.getByRole('button', { name: 'Buy Bitcoin' })
  await user.click(await screen.findByRole('button', { name: 'Buy Bitcoin' }))
  expect(await screen.findByRole('dialog')).toBeVisible()
  stale = true
  await act(async () => {
    await queryClient.refetchQueries({ queryKey: ['market', 'coin', 1] })
  })
  expect(await screen.findByText('This price is outdated')).toBeVisible()
  expect(screen.queryByRole('dialog')).toBeNull()
  expect(buy()).toBeDisabled()
  expect(screen.getByRole('button', { name: 'Sell Bitcoin' })).toBeDisabled()
  const retry = screen.getByRole('button', { name: 'Try again' })
  await user.click(retry)
  await waitFor(() => expect(retry).toBeEnabled())
  expect(buy()).toBeDisabled()
  expect(posts).toHaveLength(0)
  stale = false
  await user.click(retry)
  await waitFor(() => expect(buy()).toBeEnabled())
  expect(screen.queryByText('This price is outdated')).toBeNull()
  expect(screen.queryByRole('dialog')).toBeNull()
})

async function arrange() {
  const state = {
    user: 'A',
    posts: [] as RequestInit[],
    response: async () => jsonResponse({}, 409),
  }
  vi.stubGlobal('fetch', async (url: string, init: RequestInit) => {
    if (url === '/api/billing/entitlements')
      return jsonResponse({ data: freePlan })
    if (url === '/api/me') return jsonResponse({ data: { id: state.user } })
    if (url === '/api/auth/antiforgery')
      return jsonResponse({
        data: { headerName: 'X-Test', requestToken: 'token' },
      })
    if (url === '/api/portfolio')
      return jsonResponse({
        data: {
          holdings: [holding],
          totalValueUsd: 100,
          isValuationComplete: true,
        },
      })
    if (url.startsWith('/api/portfolio/transactions?'))
      return jsonResponse({ data: { page: 1, hasNext: false, items: [] } })
    if (url === '/api/portfolio/transactions') {
      state.posts.push(init)
      return state.response()
    }
    throw Error('Unexpected request ' + url)
  })
  const { user } = await renderPage('/portfolio')
  await user.click(await screen.findByRole('button', { name: 'Sell Bitcoin' }))
  const modal = within(await screen.findByRole('dialog'))
  const input = modal.getByRole('textbox', { name: /Quantity/ })
  const submit = modal.getByRole('button', { name: 'Confirm sell' })
  return { state, modal, user, input, submit }
}

it('keeps invalid quantities editable and handles conflicts and quote outages', async () => {
  const { state, user, input, submit } = await arrange()
  for (const value of ['0', '-1', '1e2', '0.00000000000000001', '2']) {
    fireEvent.change(input, { target: { value } })
    await user.click(submit)
    expect(input).toHaveValue(value)
    expect(input).toHaveAttribute('aria-invalid', 'true')
  }
  expect(state.posts).toHaveLength(0)
  await user.clear(input)
  await user.type(input, '0.5')
  await user.click(submit)
  expect(await screen.findByText(/Insufficient holdings/)).toBeVisible()
  expect(input).toHaveValue('0.5')
  state.response = async () => jsonResponse({}, 503)
  await user.click(submit)
  expect(await screen.findByText(/temporarily unavailable/)).toBeVisible()
  expect(input).toHaveValue('0.5')
  expect(state.posts).toHaveLength(2)
})

it('locks the form during submission and uses the server receipt', async () => {
  const { state, user, input, submit, modal } = await arrange()
  const pending = pendingResponse()
  state.response = () => pending.response
  await user.type(input, '0.1234567890123456')
  const form = submit.closest('form')!
  fireEvent.submit(form)
  fireEvent.submit(form)
  await waitFor(() => expect(state.posts).toHaveLength(1))
  expect(input).toBeDisabled()
  expect(state.posts[0].headers).toMatchObject({ 'X-Test': 'token' })
  expect(JSON.parse(String(state.posts[0].body))).toEqual({
    cmcCoinId: 1,
    quantity: '0.1234567890123456',
    side: 'SELL',
  })
  pending.finish(
    jsonResponse(
      {
        data: {
          id: 8,
          cmcCoinId: 1,
          side: 'SELL',
          quantity: 0.1234567890123456,
          unitPriceUsd: 110,
          totalUsd: 13.580246791358016,
        },
      },
      201,
    ),
  )
  expect(await modal.findByText('Virtual sale confirmed')).toBeVisible()
  expect(modal.getByText('$13.58')).toBeVisible()
  expect(state.posts).toHaveLength(1)
})

it('does not submit after an account switch', async () => {
  const { state, user, input, submit } = await arrange()
  await user.type(input, '0.5')
  state.user = 'B'
  await user.click(submit)
  await waitFor(() =>
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument(),
  )
  expect(state.posts).toHaveLength(0)
})
