// @vitest-environment node
import { expect, it } from 'vitest'
import { exportTransactions } from '../../src/api/portfolio'
import { mockFetch } from '../support/api'

it('requests the entire history and accepts a header-only CSV', async () => {
  const header =
    'TransactionId,OccurredAtUtc,CoinId,Symbol,Side,Quantity,UnitPriceUsd,TotalUsd\r\n'
  const api = mockFetch().mockResolvedValue(
    new Response(header, {
      headers: { 'Content-Type': 'text/csv; charset=utf-8' },
    }),
  )
  const file = await exportTransactions(new AbortController().signal)
  expect(api).toHaveBeenCalledWith(
    '/api/portfolio/export.csv',
    expect.objectContaining({ headers: { Accept: 'text/csv' } }),
  )
  expect(await file.text()).toBe(header)
})

it.each([401, 403, 500])(
  'rejects HTTP %i even with a CSV media type',
  async (status) => {
    mockFetch().mockResolvedValue(
      new Response('Error', {
        status,
        headers: { 'Content-Type': 'text/csv' },
      }),
    )
    await expect(
      exportTransactions(new AbortController().signal),
    ).rejects.toMatchObject({ status })
  },
)

it.each([
  ['application/json', '{}'],
  ['text/html', '<html>'],
  ['text/csv', ''],
])('rejects invalid %s downloads', async (type, body) => {
  mockFetch().mockResolvedValue(
    new Response(body, { headers: { 'Content-Type': type } }),
  )
  await expect(
    exportTransactions(new AbortController().signal),
  ).rejects.toThrow()
})

it('propagates cancellation to the CSV request', async () => {
  const controller = new AbortController()
  mockFetch().mockImplementation(async (_, options) => {
    options?.signal?.throwIfAborted()
    throw new Error('Missing cancellation')
  })
  controller.abort()
  await expect(exportTransactions(controller.signal)).rejects.toMatchObject({
    name: 'AbortError',
  })
})

it('reports a network failure without returning a file', async () => {
  mockFetch().mockRejectedValue(new TypeError('Offline'))
  await expect(
    exportTransactions(new AbortController().signal),
  ).rejects.toThrow('Offline')
})
