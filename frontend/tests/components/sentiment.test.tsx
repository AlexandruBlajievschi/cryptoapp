import { act, screen } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import { jsonResponse, mockFetch, pendingResponse } from '../support/api'
import {
  bitcoin,
  marketSentiment,
  unavailableSentiment,
} from '../support/coins'
import { renderPage } from '../support/renderPage'

it.each([
  [0, 'Extreme Fear'],
  [100, 'Extreme Greed'],
] as const)(
  'shows a score of %i even if prices cannot load',
  async (score, classification) => {
    mockFetch(async () =>
      jsonResponse({ data: { ...marketSentiment, score, classification } }),
    ).mockResolvedValue(jsonResponse({}, 503))
    await renderPage()
    expect(await screen.findByText('Market data is unavailable')).toBeVisible()
    const meter = await screen.findByRole('meter', { name: 'Market sentiment' })
    expect(meter).toHaveAttribute('aria-valuenow', String(score))
    expect(screen.getByText(classification)).toBeVisible()
    expect(screen.getByText('21 Dec 2026, 00:00 UTC')).toHaveAttribute(
      'datetime',
      marketSentiment.timestamp,
    )
    expect(
      screen.getByRole('link', { name: 'Source: Alternative.me' }),
    ).toHaveAttribute(
      'href',
      'https://alternative.me/crypto/fear-and-greed-index/',
    )
  },
)

it('keeps prices visible while sentiment loads and when the provider has no reading', async () => {
  const pending = pendingResponse()
  mockFetch(() => pending.response).mockResolvedValue(
    jsonResponse({ data: [bitcoin] }),
  )
  await renderPage()
  expect(await screen.findByRole('link', { name: 'Bitcoin' })).toBeVisible()
  expect(
    screen.getByRole('status', { name: 'Loading market sentiment' }),
  ).toBeVisible()
  await act(async () => {
    pending.finish(jsonResponse({ data: unavailableSentiment }))
  })
  expect(
    await screen.findByText(/Market sentiment is temporarily unavailable/),
  ).toBeVisible()
  expect(screen.queryByRole('meter')).toBeNull()
  expect(screen.getByRole('link', { name: 'Bitcoin' })).toBeVisible()
})

it('retries only sentiment when the request fails', async () => {
  const load = vi
    .fn<() => Promise<Response>>()
    .mockResolvedValueOnce(jsonResponse({}, 503))
    .mockResolvedValueOnce(jsonResponse({ data: marketSentiment }))
  const prices = mockFetch(load).mockResolvedValue(
    jsonResponse({ data: [bitcoin] }),
  )
  const { user } = await renderPage()
  await user.click(
    await screen.findByRole('button', { name: 'Retry sentiment' }),
  )
  expect(await screen.findByRole('meter')).toHaveAttribute(
    'aria-valuenow',
    String(marketSentiment.score),
  )
  expect(load).toHaveBeenCalledTimes(2)
  expect(prices).toHaveBeenCalledTimes(1)
})

it.each([
  { score: -1 },
  { score: 101 },
  { score: 1.5 },
  { classification: '  ' },
  { timestamp: 'invalid' },
])('rejects malformed sentiment %j', async (invalid) => {
  mockFetch(async () =>
    jsonResponse({ data: { ...marketSentiment, ...invalid } }),
  ).mockResolvedValue(jsonResponse({ data: [bitcoin] }))
  await renderPage()
  expect(
    await screen.findByText(/couldn’t load market sentiment/),
  ).toBeVisible()
  expect(screen.queryByRole('meter')).toBeNull()
})
