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

function validList(list: Watchlist) {
  return (
    list &&
    positiveId(list.id) &&
    typeof list.name === 'string' &&
    !!list.name.trim() &&
    typeof list.isDefault === 'boolean' &&
    positiveId(list.coinLimit) &&
    Array.isArray(list.coinIds) &&
    list.coinIds.every(positiveId) &&
    new Set(list.coinIds).size === list.coinIds.length
  )
}

export async function getWatchlists(signal: AbortSignal) {
  const { data } = await getJson<{ data: Watchlist[] }>(
    '/api/watchlists',
    signal,
  )
  if (
    !Array.isArray(data) ||
    !data.every(validList) ||
    data.filter((list) => list.isDefault).length !== 1 ||
    new Set(data.map((list) => list.id)).size !== data.length
  )
    throw new Error('Invalid watchlists')
  return data
}

export async function createWatchlist(name: string) {
  const { data } = await postJson<{ data: Watchlist }>(
    '/api/watchlists',
    { name: name.trim() },
    undefined,
    await antiforgeryHeaders(),
  )
  if (!validList(data) || data.isDefault)
    throw new Error('Invalid created watchlist')
  return data
}

export type CoinChange = {
  listId: number
  coinId: number
  remove: boolean
}

export async function changeWatchlist({ listId, coinId, remove }: CoinChange) {
  const headers = await antiforgeryHeaders()
  const path = '/api/watchlists/' + listId + '/coins'
  if (remove) return deleteJson(path + '/' + coinId, undefined, headers)
  return postJson(path, { cmcCoinId: coinId }, undefined, headers)
}
