// @vitest-environment node
import { describe, expect, it } from 'vitest'
import { getMarketCoin } from '../../src/api/getMarketCoin'
import { getMarketCoins } from '../../src/api/getMarketCoins'
import { bitcoin, litecoin } from '../support/coins'
import { jsonResponse, marketResponse, mockFetch } from '../support/api'

it.each(['HIT', 'MISS', 'STALE'] as const)(
  'reads %s from both display endpoints without changing quote times',
  async (status) => {
    mockFetch()
      .mockResolvedValueOnce(marketResponse([bitcoin], status))
      .mockResolvedValueOnce(marketResponse(bitcoin, status))
    const isStale = status === 'STALE'
    expect(await getMarketCoins()).toEqual({ data: [bitcoin], isStale })
    expect(await getMarketCoin(1)).toEqual({ data: bitcoin, isStale })
  },
)

describe('Market API: listing', () => {
  it('requests the top 50 and unwraps the data array', async () => {
    // Arrange
    const api = mockFetch().mockResolvedValue(jsonResponse({ data: [bitcoin] }))
    // Act
    const coins = await getMarketCoins()
    // Assert
    expect(coins).toEqual({ data: [bitcoin], isStale: false })
    expect(api).toHaveBeenCalledWith(
      '/api/market/coins?limit=50&allowStale=true',
      expect.anything(),
    )
  })

  it('accepts a genuinely empty list', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({ data: [] }))
    // Act
    const coins = await getMarketCoins()
    // Assert
    expect(coins).toEqual({ data: [], isStale: false })
  })

  it('rejects an invalid envelope instead of pretending the market is empty', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({ data: null }))
    // Act
    const request = getMarketCoins()
    // Assert
    await expect(request).rejects.toThrow('unexpected response')
  })
})

describe('Market API: a single coin', () => {
  it('requests a coin by its ID and unwraps its data', async () => {
    // Arrange
    const api = mockFetch().mockResolvedValue(jsonResponse({ data: litecoin }))
    // Act
    const coin = await getMarketCoin(2)
    // Assert
    expect(coin).toEqual({ data: litecoin, isStale: false })
    expect(api).toHaveBeenCalledWith(
      '/api/market/coins/2?allowStale=true',
      expect.anything(),
    )
  })

  it('rejects a response belonging to another coin', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({ data: litecoin }))
    // Act
    const request = getMarketCoin(1)
    // Assert
    await expect(request).rejects.toThrow('unexpected coin response')
  })

  it('rejects missing coin data', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({ data: null }))
    // Act
    const request = getMarketCoin(1)
    // Assert
    await expect(request).rejects.toThrow('unexpected coin response')
  })

  it('rejects a coin with a blank name', async () => {
    // Arrange
    mockFetch().mockResolvedValue(
      jsonResponse({ data: { ...bitcoin, name: ' ' } }),
    )
    // Act
    const request = getMarketCoin(1)
    // Assert
    await expect(request).rejects.toThrow('unexpected coin response')
  })

  it('rejects a non-numeric price', async () => {
    // Arrange
    mockFetch().mockResolvedValue(
      jsonResponse({ data: { ...bitcoin, priceUsd: '60000' } }),
    )
    // Act
    const request = getMarketCoin(1)
    // Assert
    await expect(request).rejects.toThrow('unexpected coin response')
  })
})
