import { act, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { mockFetch, jsonResponse, pendingResponse } from '../support/api'
import { bitcoin, litecoin } from '../support/coins'
import { renderPage } from '../support/renderPage'

describe('Coin details', () => {
  it('shows loading before the requested coin arrives', async () => {
    // Arrange
    const api = mockFetch()
    const request = pendingResponse()
    api.mockReturnValue(request.response)
    // Act
    await renderPage('/coins/1')
    // Assert
    expect(
      screen.getByRole('status', { name: 'Loading coin details' }),
    ).toBeVisible()
    await act(async () => {
      request.finish(jsonResponse({ data: bitcoin }))
    })
    expect(
      await screen.findByRole('heading', { name: 'Bitcoin' }),
    ).toBeVisible()
  })

  it('loads the URL coin ID and explains its key metrics', async () => {
    // Arrange
    const api = mockFetch().mockResolvedValue(jsonResponse({ data: litecoin }))
    // Act
    await renderPage('/coins/2')
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'Litecoin' }),
    ).toBeVisible()
    expect(api).toHaveBeenCalledWith('/api/market/coins/2', expect.anything())
    expect(
      screen.getByText(/The latest reported price of one coin/),
    ).toBeVisible()
    expect(screen.getByText(/The reported US-dollar value/)).toBeVisible()
    expect(screen.getByText(/not a quality or safety rating/)).toBeVisible()
    expect(
      screen.getByRole('link', { name: 'Back to market' }),
    ).toHaveAttribute('href', '/dashboard')
  })

  it('shows not found for a missing coin, with back navigation and no outage retry', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({}, 404))
    // Act
    await renderPage('/coins/99999999')
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'Coin not found' }),
    ).toBeVisible()
    expect(screen.getByRole('link', { name: 'Back to market' })).toBeVisible()
    expect(
      screen.queryByRole('button', { name: 'Try again' }),
    ).not.toBeInTheDocument()
  })

  it('rejects a non-numeric URL without requesting the API', async () => {
    // Arrange
    const api = mockFetch()
    // Act
    await renderPage('/coins/bitcoin')
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'Invalid coin ID' }),
    ).toBeVisible()
    expect(api).not.toHaveBeenCalled()
  })

  it('rejects zero without requesting the API', async () => {
    // Arrange
    const api = mockFetch()
    // Act
    await renderPage('/coins/0')
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'Invalid coin ID' }),
    ).toBeVisible()
    expect(api).not.toHaveBeenCalled()
  })

  it('rejects IDs outside the backend integer range without requesting the API', async () => {
    // Arrange
    const api = mockFetch()
    // Act
    await renderPage('/coins/2147483648')
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'Invalid coin ID' }),
    ).toBeVisible()
    expect(api).not.toHaveBeenCalled()
  })

  it('recovers from a provider outage when the user retries', async () => {
    // Arrange
    const api = mockFetch()
    api
      .mockResolvedValueOnce(jsonResponse({}, 503))
      .mockResolvedValueOnce(jsonResponse({ data: bitcoin }))
    const { user } = await renderPage('/coins/1')
    expect(await screen.findByText('Coin data is unavailable')).toBeVisible()
    // Act
    await user.click(screen.getByRole('button', { name: 'Try again' }))
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'Bitcoin' }),
    ).toBeVisible()
    expect(screen.queryByText('Coin not found')).not.toBeInTheDocument()
  })

  it('does not display another coin when the API returns a mismatched ID', async () => {
    // Arrange
    mockFetch().mockResolvedValue(jsonResponse({ data: litecoin }))
    // Act
    await renderPage('/coins/1')
    // Assert
    expect(await screen.findByText('Coin data is unavailable')).toBeVisible()
    expect(
      screen.queryByRole('heading', { name: 'Litecoin' }),
    ).not.toBeInTheDocument()
  })

  it('keeps the old quote and retrieval time when refresh fails', async () => {
    // Arrange
    const api = mockFetch()
    api
      .mockResolvedValueOnce(jsonResponse({ data: bitcoin }))
      .mockResolvedValueOnce(jsonResponse({}, 503))
    const { user } = await renderPage('/coins/1')
    await screen.findByRole('heading', { name: 'Bitcoin' })
    const retrievalTime = screen
      .getByText(/Retrieved:/)
      .querySelector('time')?.dateTime
    // Act
    await user.click(screen.getByRole('button', { name: 'Refresh price' }))
    // Assert
    expect(await screen.findByText('Could not update this coin')).toBeVisible()
    expect(screen.getByText('$60,000.50')).toBeVisible()
    expect(screen.getByText(/Retrieved:/).querySelector('time')?.dateTime).toBe(
      retrievalTime,
    )
  })

  it('keeps the current quote while refreshing, then displays the new price and quote time', async () => {
    // Arrange
    const api = mockFetch()
    const refresh = pendingResponse()
    api
      .mockResolvedValueOnce(jsonResponse({ data: bitcoin }))
      .mockReturnValueOnce(refresh.response)
    const { user } = await renderPage('/coins/1')
    await screen.findByRole('heading', { name: 'Bitcoin' })

    // Act
    await user.click(screen.getByRole('button', { name: 'Refresh price' }))

    // Assert: the current snapshot remains until the new one arrives.
    expect(
      screen.getByText('Updating quote. Your current snapshot stays visible.'),
    ).toBeVisible()
    expect(screen.getByText('$60,000.50')).toBeVisible()
    await act(async () => {
      refresh.finish(
        jsonResponse({
          data: {
            ...bitcoin,
            priceUsd: 61000,
            lastUpdatedUtc: '2026-12-12T11:00:00Z',
          },
        }),
      )
    })
    expect(await screen.findByText('$61,000.00')).toBeVisible()
    expect(
      screen.getByText(/Quote updated:/).querySelector('time'),
    ).toHaveAttribute('datetime', '2026-12-12T11:00:00.000Z')
  })

  it('does not show the previous coin while a different coin is loading', async () => {
    // Arrange
    const api = mockFetch()
    const nextCoin = pendingResponse()
    api
      .mockResolvedValueOnce(jsonResponse({ data: bitcoin }))
      .mockReturnValueOnce(nextCoin.response)
    const { router } = await renderPage('/coins/1')
    await screen.findByRole('heading', { name: 'Bitcoin' })

    // Act
    await act(async () => {
      await router.navigate({ to: '/coins/$id', params: { id: '2' } })
    })

    // Assert: each URL has its own data, including while its request is pending.
    expect(
      screen.getByRole('status', { name: 'Loading coin details' }),
    ).toBeVisible()
    expect(
      screen.queryByRole('heading', { name: 'Bitcoin' }),
    ).not.toBeInTheDocument()
    await act(async () => {
      nextCoin.finish(jsonResponse({ data: litecoin }))
    })
    expect(
      await screen.findByRole('heading', { name: 'Litecoin' }),
    ).toBeVisible()
    expect(api).toHaveBeenLastCalledWith(
      '/api/market/coins/2',
      expect.anything(),
    )
  })

  it('labels an invalid quote timestamp unavailable instead of inventing a freshness time', async () => {
    // Arrange
    mockFetch().mockResolvedValue(
      jsonResponse({ data: { ...bitcoin, lastUpdatedUtc: 'invalid' } }),
    )

    // Act
    await renderPage('/coins/1')

    // Assert
    await screen.findByRole('heading', { name: 'Bitcoin' })
    expect(screen.getByText(/Quote updated:/)).toHaveTextContent(
      'Quote updated: Unavailable',
    )
    expect(screen.getByText(/Quote updated:/).querySelector('time')).toBeNull()
    expect(
      screen.getByText(/Retrieved:/).querySelector('time'),
    ).toBeInTheDocument()
  })
})
