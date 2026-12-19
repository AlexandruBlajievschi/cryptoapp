import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { mockFetch } from '../support/api'
import { renderPage } from '../support/renderPage'

describe('Main navigation', () => {
  it('shows all seven destinations and marks only the current one active', async () => {
    // Arrange
    mockFetch()
    // Act
    await renderPage('/')
    // Assert
    await screen.findByRole('link', { name: 'Log in / Register' })
    const navigation = screen.getByRole('navigation', {
      name: 'Main navigation',
    })
    expect(
      within(navigation)
        .getAllByRole('link')
        .map((link) => link.textContent),
    ).toEqual([
      'Home',
      'Log in / Register',
      'Dashboard',
      'Learn',
      'Portfolio',
      'Premium',
      'Watchlist',
    ])
    expect(
      within(navigation).getByRole('link', { name: 'Home' }),
    ).toHaveAttribute('aria-current', 'page')
    expect(navigation.querySelectorAll('[aria-current="page"]')).toHaveLength(1)
  })

  it('opens a destination using Tab and Enter', async () => {
    // Arrange
    const api = mockFetch()
    const { user } = await renderPage('/')
    // Act
    await user.tab() // Skip to content
    await user.tab() // Home
    await user.tab() // Account
    expect(
      screen.getByRole('link', { name: 'Log in / Register' }),
    ).toHaveFocus()
    await user.keyboard('{Enter}')
    // Assert
    expect(await screen.findByRole('heading', { name: 'Log in' })).toBeVisible()
    expect(
      screen.getByRole('link', { name: 'Log in / Register' }),
    ).toHaveAttribute('aria-current', 'page')
    expect(api).not.toHaveBeenCalled()
  })

  it('shows a recoverable not-found page for an unknown URL', async () => {
    // Arrange
    mockFetch()
    const { user } = await renderPage('/this-page-does-not-exist')
    expect(
      await screen.findByRole('heading', { name: '404 - Page Not Found' }),
    ).toBeVisible()
    // Act
    await user.click(screen.getByRole('link', { name: 'Home' }))
    // Assert
    expect(
      await screen.findByRole('heading', {
        name: 'Welcome to the Crypto Guide application',
      }),
    ).toBeVisible()
  })
})
