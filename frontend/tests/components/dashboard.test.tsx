import { act, screen, waitFor, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import {
  mockFetch,
  jsonResponse,
  marketResponse,
  pendingResponse,
} from '../support/api'
import { bitcoin, ethereum, litecoin, marketCoins } from '../support/coins'
import { renderPage } from '../support/renderPage'

function displayedCoinNames() {
  return within(screen.getByRole('table'))
    .queryAllByRole('link')
    .map((link) => link.textContent)
}

describe('Dashboard: loading and failures', () => {
  it('keeps stale prices searchable and clears the warning on recovery', async () => {
    mockFetch()
      .mockResolvedValueOnce(marketResponse(marketCoins, 'STALE'))
      .mockResolvedValueOnce(
        marketResponse([{ ...bitcoin, priceUsd: 61000 }], 'MISS'),
      )
    const { user } = await renderPage()
    expect(await screen.findByText('Prices may be outdated')).toBeVisible()
    await user.type(
      screen.getByRole('textbox', { name: 'Search coins' }),
      'BTC',
    )
    expect(displayedCoinNames()).toEqual(['Bitcoin'])
    await user.click(screen.getByRole('button', { name: 'Try again' }))
    expect(await screen.findByText('$61,000.00')).toBeVisible()
    expect(screen.queryByText('Prices may be outdated')).toBeNull()
  })

  it('shows a skeleton until market prices arrive', async () => {
    // Arrange
    const api = mockFetch()
    const request = pendingResponse()
    api.mockReturnValue(request.response)

    // Act
    await renderPage()

    // Assert
    expect(
      screen.getByRole('status', { name: 'Loading market data' }),
    ).toBeVisible()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
    await act(async () => {
      request.finish(jsonResponse({ data: [bitcoin] }))
    })
    expect(await screen.findByRole('link', { name: 'Bitcoin' })).toBeVisible()
  })

  it('shows an empty-market message when the API returns no coins', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({ data: [] }))
    // Act
    await renderPage()
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'No coins to show yet' }),
    ).toBeVisible()
    expect(
      screen.queryByText('No coins match your search'),
    ).not.toBeInTheDocument()
  })

  it('recovers from a failed first request when the user tries again', async () => {
    // Arrange
    const api = mockFetch()
    api.mockResolvedValueOnce(jsonResponse({}, 503))
    api.mockResolvedValueOnce(jsonResponse({ data: [bitcoin] }))
    const { user } = await renderPage()
    expect(
      await screen.findByRole('heading', {
        name: 'Market data is unavailable',
      }),
    ).toBeVisible()
    // Act
    await user.click(screen.getByRole('button', { name: 'Try again' }))
    // Assert
    expect(await screen.findByRole('link', { name: 'Bitcoin' })).toBeVisible()
    expect(api).toHaveBeenCalledTimes(2)
  })

  it('treats a malformed market response as an error instead of an empty market', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({ data: null }))
    // Act
    await renderPage()
    // Assert
    expect(
      await screen.findByRole('heading', {
        name: 'Market data is unavailable',
      }),
    ).toBeVisible()
    expect(screen.queryByText('No coins to show yet')).not.toBeInTheDocument()
  })
})

describe('Dashboard: market requests', () => {
  it('checks the API on return and hides expired prices on failure', async () => {
    const api = mockFetch()
    api
      .mockResolvedValueOnce(jsonResponse({ data: [bitcoin] }))
      .mockResolvedValueOnce(jsonResponse({ data: bitcoin }))
      .mockResolvedValueOnce(jsonResponse({}, 503))
    const { user } = await renderPage()
    await user.click(await screen.findByRole('link', { name: 'Bitcoin' }))
    await user.click(
      await screen.findByRole('link', { name: 'Back to market' }),
    )
    expect(await screen.findByText('Market data is unavailable')).toBeVisible()
    expect(screen.queryByText('$60,000.50')).toBeNull()
    expect(screen.queryByRole('button', { name: 'Refresh prices' })).toBeNull()
  })

  it('keeps search and sorting when a new snapshot changes the order', async () => {
    // Arrange
    const api = mockFetch()
    api.mockResolvedValueOnce(jsonResponse({ data: marketCoins }))
    api.mockResolvedValueOnce(
      jsonResponse({
        data: [bitcoin, ethereum, { ...litecoin, priceUsd: 80000 }],
      }),
    )
    const { user, queryClient } = await renderPage()
    await screen.findByRole('link', { name: 'Bitcoin' })
    await user.type(
      screen.getByRole('textbox', { name: 'Search coins' }),
      'coin',
    )
    await user.click(
      screen.getByRole('button', { name: 'Price (USD): sort ascending' }),
    )
    expect(displayedCoinNames()).toEqual(['Litecoin', 'Bitcoin'])
    // Act
    await act(async () => {
      await queryClient.invalidateQueries({ queryKey: ['market'] })
    })
    // Assert
    await waitFor(() =>
      expect(displayedCoinNames()).toEqual(['Bitcoin', 'Litecoin']),
    )
    expect(screen.getByRole('textbox', { name: 'Search coins' })).toHaveValue(
      'coin',
    )
  })
})

describe('Dashboard: using the table', () => {
  it('restores rank order on the third header click without clearing search or changing the cache', async () => {
    // Arrange
    const api = mockFetch().mockResolvedValue(
      jsonResponse({ data: marketCoins }),
    )
    const { user, queryClient } = await renderPage()
    await screen.findByRole('link', { name: 'Bitcoin' })
    const originalCache = structuredClone(
      queryClient.getQueryData(['market', 'coins']),
    )
    await user.type(
      screen.getByRole('textbox', { name: 'Search coins' }),
      'coin',
    )
    // Act and assert: one click per transition
    await user.click(
      screen.getByRole('button', { name: 'Name: sort ascending' }),
    )
    expect(displayedCoinNames()).toEqual(['Bitcoin', 'Litecoin'])
    await user.click(
      screen.getByRole('button', { name: 'Name: sort descending' }),
    )
    expect(displayedCoinNames()).toEqual(['Litecoin', 'Bitcoin'])
    await user.click(
      screen.getByRole('button', { name: 'Name: restore default rank order' }),
    )
    expect(displayedCoinNames()).toEqual(['Bitcoin', 'Litecoin'])
    expect(screen.getByRole('textbox', { name: 'Search coins' })).toHaveValue(
      'coin',
    )
    expect(queryClient.getQueryData(['market', 'coins'])).toEqual(originalCache)
    expect(api).toHaveBeenCalledTimes(1)
  })

  it('lets the user recover from no matching coins by clearing search', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({ data: marketCoins }))
    const { user } = await renderPage()
    await screen.findByRole('link', { name: 'Bitcoin' })
    const search = screen.getByRole('textbox', { name: 'Search coins' })
    // Act
    await user.type(search, 'no-such-coin')
    // Assert
    expect(
      screen.getByRole('heading', { name: 'No coins match your search' }),
    ).toBeVisible()
    expect(
      screen.getByRole('button', { name: 'Name: sort ascending' }),
    ).toBeVisible()
    await user.clear(search)
    expect(displayedCoinNames()).toEqual(['Bitcoin', 'Ethereum', 'Litecoin'])
  })

  it('opens the clicked coin using its ID, even when its rank is different', async () => {
    // Arrange
    const api = mockFetch()
    api
      .mockResolvedValueOnce(jsonResponse({ data: [litecoin] }))
      .mockResolvedValueOnce(jsonResponse({ data: litecoin }))
    const { user } = await renderPage()
    const coinLink = await screen.findByRole('link', {
      name: 'Litecoin',
    })
    // Act: click a non-link cell in the coin row
    await user.click(within(coinLink.closest('tr')!).getByText('12'))
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'Litecoin' }),
    ).toBeVisible()
    expect(api).toHaveBeenLastCalledWith(
      '/api/market/coins/2?allowStale=true',
      expect.anything(),
    )
  })

  it('requests a new snapshot after visiting a coin and returning', async () => {
    // Arrange
    const api = mockFetch()
    api
      .mockResolvedValueOnce(jsonResponse({ data: [bitcoin] }))
      .mockResolvedValueOnce(jsonResponse({ data: bitcoin }))
      .mockResolvedValueOnce(jsonResponse({ data: [litecoin] }))
    const { user } = await renderPage()
    await user.click(await screen.findByRole('link', { name: 'Bitcoin' }))
    await screen.findByRole('heading', { name: 'Bitcoin' })
    // Act
    await user.click(screen.getByRole('link', { name: 'Back to market' }))
    // Assert
    expect(await screen.findByRole('link', { name: 'Litecoin' })).toBeVisible()
    expect(api).toHaveBeenCalledTimes(3)
  })
})

describe('Dashboard: incremental rendering', () => {
  it('supports a partial last batch and resets the row limit when search changes', async () => {
    // Arrange
    const coins = Array.from({ length: 13 }, (_, index) => ({
      ...bitcoin,
      id: index + 1,
      rank: index + 1,
      name: 'Coin ' + (index + 1),
    }))
    const api = mockFetch().mockResolvedValueOnce(jsonResponse({ data: coins }))
    const { user } = await renderPage()
    const more = await screen.findByRole('button', { name: 'Show more coins' })
    expect(displayedCoinNames()).toHaveLength(10)

    // Act
    await user.click(more)
    expect(displayedCoinNames()).toHaveLength(13)
    expect(more).not.toBeInTheDocument()
    const search = screen.getByRole('textbox', { name: 'Search coins' })
    await user.type(search, 'Coin 13')
    expect(displayedCoinNames()).toEqual(['Coin 13'])
    await user.clear(search)

    // Assert
    expect(displayedCoinNames()).toHaveLength(10)
    expect(api).toHaveBeenCalledTimes(1)
  })
})
