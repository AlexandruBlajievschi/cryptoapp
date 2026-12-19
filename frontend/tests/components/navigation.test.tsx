import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { mockFetch } from '../support/api'
import { renderPage } from '../support/renderPage'

describe('Main navigation', () => {
  it('shows six main links and a separate account action and marks only the current one active', async () => {
    // Arrange
    mockFetch()
    // Act
    await renderPage('/')
    // Assert
    await screen.findByRole('button', { name: 'Sign in' })
    const navigation = screen.getByRole('navigation', {
      name: 'Main navigation',
    })
    expect(
      within(navigation)
        .getAllByRole('link')
        .map((link) => link.textContent),
    ).toEqual([
      'Home',
      'Dashboard',
      'Learn',
      'Portfolio',
      'Watchlist',
      'Premium',
    ])
    expect(
      within(navigation).getByRole('link', { name: 'Home' }),
    ).toHaveAttribute('aria-current', 'page')
    expect(navigation.querySelectorAll('[aria-current="page"]')).toHaveLength(1)
  })

  it('opens the account dialog using Tab and Enter', async () => {
    // Arrange
    const api = mockFetch()
    const { user } = await renderPage('/')
    // Act
    screen.getByRole('link', { name: 'Premium' }).focus()
    await user.tab()
    expect(screen.getByRole('button', { name: 'Sign in' })).toHaveFocus()
    await user.keyboard('{Enter}')
    // Assert
    const dialog = await screen.findByRole('dialog', { name: 'Account access' })
    expect(
      await within(dialog).findByRole('button', { name: 'Log in' }),
    ).toBeVisible()
    expect(screen.getByRole('link', { name: 'Home' })).toHaveAttribute(
      'aria-current',
      'page',
    )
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
