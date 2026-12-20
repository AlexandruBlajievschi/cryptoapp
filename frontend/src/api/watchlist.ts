import { deleteJson, getJson, postJson } from '../lib/http'
import { antiforgeryHeaders } from './auth'

export type Watchlist = {
  id: number
  name: string
  isDefault: boolean
  coinIds: number[]
  coinLimit: number
}

function positiveId(value: number) {
  return Number.isInteger(value) && value > 0 && value <= 2_147_483_647
}

export async function getWatchlist(signal: AbortSignal): Promise<Watchlist> {
  const { data } = await getJson<{ data: Watchlist[] }>(
    '/api/watchlists',
    signal,
  )
  const list =
    Array.isArray(data) && data.find((item) => item?.isDefault === true)
  if (
    !list ||
    !positiveId(list.id) ||
    typeof list.name !== 'string' ||
    !list.name.trim() ||
    !positiveId(list.coinLimit) ||
    !Array.isArray(list.coinIds) ||
    !list.coinIds.every(positiveId) ||
    new Set(list.coinIds).size !== list.coinIds.length
  )
    throw new Error('Invalid default watchlist')
  return list
}

export async function changeWatchlist({
  listId,
  coinId,
  remove,
}: {
  listId: number
  coinId: number
  remove: boolean
}) {
  const headers = await antiforgeryHeaders()
  const path = '/api/watchlists/' + listId + '/coins'
  if (remove) return deleteJson(path + '/' + coinId, undefined, headers)
  return postJson(path, { cmcCoinId: coinId }, undefined, headers)
}
