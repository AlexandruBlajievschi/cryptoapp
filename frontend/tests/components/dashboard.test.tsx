import { act, screen, waitFor, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { mockFetch, jsonResponse, pendingResponse } from '../support/api'
import { bitcoin, ethereum, litecoin, marketCoins } from '../support/coins'
import { renderPage } from '../support/renderPage'

function displayedCoinNames() {
  return within(screen.getByRole('table'))
    .queryAllByRole('link')
    .map((link) => link.textContent)
}

describe('Dashboard: loading and failures', () => {
  it('shows a loading message until market prices arrive', async () => {
    // Arrange
    const api = mockFetch()
    const request = pendingResponse()
    api.mockReturnValue(request.response)

    // Act
    await renderPage()

    // Assert
    expect(
      screen.getByRole('heading', { name: 'Loading market data' }),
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

describe('Dashboard: refreshing prices', () => {
  it('keeps the previous prices visible while a refresh is pending', async () => {
    // Arrange
    const api = mockFetch()
    const refresh = pendingResponse()
    api
      .mockResolvedValueOnce(jsonResponse({ data: [bitcoin] }))
      .mockReturnValueOnce(refresh.response)
    const { user } = await renderPage()
    await screen.findByRole('link', { name: 'Bitcoin' })
    // Act
    await user.click(screen.getByRole('button', { name: 'Refresh prices' }))
    // Assert
    expect(
      await screen.findByText(
        'Updating quotes. Your current snapshot stays visible.',
      ),
    ).toBeVisible()
    expect(screen.getByText('$60,000.50')).toBeVisible()
    await act(async () => {
      refresh.finish(jsonResponse({ data: [{ ...bitcoin, priceUsd: 61000 }] }))
    })
    expect(await screen.findByText('$61,000.00')).toBeVisible()
  })

  it('keeps prices and retrieval time when refresh fails', async () => {
    // Arrange
    const api = mockFetch()
    api
      .mockResolvedValueOnce(jsonResponse({ data: [bitcoin] }))
      .mockResolvedValueOnce(jsonResponse({}, 503))
    const { user } = await renderPage()
    await screen.findByRole('link', { name: 'Bitcoin' })
    const retrievalTime = screen
      .getByText(/Retrieved:/)
      .querySelector('time')?.dateTime
    // Act
    await user.click(screen.getByRole('button', { name: 'Refresh prices' }))
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'Could not update prices' }),
    ).toBeVisible()
    expect(screen.getByText('$60,000.50')).toBeVisible()
    expect(screen.getByText(/Retrieved:/).querySelector('time')?.dateTime).toBe(
      retrievalTime,
    )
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
    const { user } = await renderPage()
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
    await user.click(screen.getByRole('button', { name: 'Refresh prices' }))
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
      '/api/market/coins/2',
      expect.anything(),
    )
  })

  it('reuses fresh market data after visiting a coin and returning', async () => {
    // Arrange
    const api = mockFetch()
    api
      .mockResolvedValueOnce(jsonResponse({ data: [bitcoin] }))
      .mockResolvedValueOnce(jsonResponse({ data: bitcoin }))
    const { user } = await renderPage()
    await user.click(await screen.findByRole('link', { name: 'Bitcoin' }))
    await screen.findByRole('heading', { name: 'Bitcoin' })
    // Act
    await user.click(screen.getByRole('link', { name: 'Back to market' }))
    // Assert
    expect(await screen.findByRole('link', { name: 'Bitcoin' })).toBeVisible()
    expect(api).toHaveBeenCalledTimes(2)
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
