import { screen, waitFor } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { mockFetch, jsonResponse, pendingResponse } from '../support/api'
import { renderPage } from '../support/renderPage'

const lesson = { id: 4, title: 'Blockchain', slug: 'blockchain', sortOrder: 1 }

describe('Learning overview', () => {
  it('shows loading and hides Start learning when the list is empty', async () => {
    // Arrange
    const pending = pendingResponse()
    mockFetch().mockReturnValueOnce(pending.response)
    // Act
    await renderPage('/learn')
    expect(
      screen.getByRole('status', { name: 'Loading lessons' }),
    ).toBeVisible()
    pending.finish(jsonResponse({ data: [] }))
    // Assert
    expect(await screen.findByText(/No lessons/)).toBeVisible()
    expect(screen.queryByRole('link', { name: 'Start learning' })).toBeNull()
  })

  it('lets a reader retry a failed list and start the first lesson', async () => {
    // Arrange
    mockFetch()
      .mockResolvedValueOnce(jsonResponse({}, 503))
      .mockResolvedValueOnce(jsonResponse({ data: [lesson] }))
    const { user } = await renderPage('/learn')
    // Act
    await user.click(await screen.findByRole('button', { name: 'Try again' }))
    // Assert
    expect(
      await screen.findByRole('link', { name: 'Start learning' }),
    ).toHaveAttribute('href', '/learn/blockchain')
  })

  it('loads the glossary on demand and filters locally without extra requests', async () => {
    // Arrange
    const api = mockFetch()
      .mockResolvedValueOnce(jsonResponse({ data: [lesson] }))
      .mockResolvedValueOnce(
        jsonResponse({
          data: [{ id: 1, term: 'Hash', definition: 'A fingerprint.' }],
        }),
      )
    const { user } = await renderPage('/learn')
    expect(api).toHaveBeenCalledTimes(1)
    // Act
    await user.click(screen.getByRole('tab', { name: 'Glossary' }))
    const search = await screen.findByLabelText('Search glossary')
    await user.type(search, ' none ')
    expect(screen.getByText(/No matching terms/)).toBeVisible()
    await user.clear(search)
    await user.type(search, ' HAsh ')
    await user.click(screen.getByRole('button', { name: 'Hash' }))
    // Assert
    await waitFor(() =>
      expect(screen.getByText('A fingerprint.')).toBeVisible(),
    )
    expect(api).toHaveBeenCalledTimes(2)
  })

  it('can retry the glossary independently and see an empty result', async () => {
    // Arrange
    mockFetch()
      .mockResolvedValueOnce(jsonResponse({ data: [lesson] }))
      .mockResolvedValueOnce(jsonResponse({}, 500))
      .mockResolvedValueOnce(jsonResponse({ data: [] }))
    const { user } = await renderPage('/learn')
    // Act
    await user.click(screen.getByRole('tab', { name: 'Glossary' }))
    await user.click(await screen.findByRole('button', { name: 'Try again' }))
    // Assert
    expect(await screen.findByText(/No glossary terms/)).toBeVisible()
  })
})

describe('Lesson reader', () => {
  it('offers a route back when a direct lesson URL is unknown', async () => {
    // Arrange
    mockFetch().mockImplementation(async (url) =>
      String(url).endsWith('/unknown')
        ? jsonResponse({}, 404)
        : jsonResponse({ data: [lesson] }),
    )
    // Act
    await renderPage('/learn/unknown')
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'Lesson not found' }),
    ).toBeVisible()
    expect(screen.getByRole('link', { name: /All lessons/ })).toHaveAttribute(
      'href',
      '/learn',
    )
  })

  it('recovers from a lesson outage and displays Markdown without raw HTML', async () => {
    // Arrange
    let available = false
    mockFetch().mockImplementation(async (url) => {
      if (String(url).endsWith('/lessons'))
        return jsonResponse({ data: [lesson] })
      return available
        ? jsonResponse({
            data: {
              ...lesson,
              content:
                '## Example\n\n**Hello**\n\n<img src="invalid" alt="unsafe">',
            },
          })
        : jsonResponse({}, 503)
    })
    const { user } = await renderPage('/learn/blockchain')
    // Act
    const retry = await screen.findByRole('button', { name: 'Try again' })
    available = true
    await user.click(retry)
    // Assert
    expect(
      await screen.findByRole('heading', { name: 'Example' }),
    ).toBeVisible()
    expect(screen.getByText('Hello').tagName).toBe('STRONG')
    expect(screen.queryByAltText('unsafe')).toBeNull()
  })
})
