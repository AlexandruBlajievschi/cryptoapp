import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { mockFetch, jsonResponse, pendingResponse } from '../support/api'
import { renderPage } from '../support/renderPage'
import { quiz } from '../support/quiz'

const button = (name: string) => screen.getByRole('button', { name })
const radio = (name: string) => screen.getByRole('radio', { name })

describe('Quiz', () => {
  it('loads on demand and retries a failed quiz request', async () => {
    const pending = pendingResponse()
    mockFetch()
      .mockResolvedValueOnce(jsonResponse({ data: [] }))
      .mockReturnValueOnce(pending.response)
      .mockResolvedValueOnce(jsonResponse({ data: quiz }))
    const { user } = await renderPage('/learn')
    await user.click(screen.getByRole('tab', { name: 'Quiz' }))
    expect(
      await screen.findByRole('status', { name: 'Loading quiz' }),
    ).toBeVisible()
    pending.finish(jsonResponse({}, 503))
    await user.click(await screen.findByRole('button', { name: 'Try again' }))
    expect(await screen.findByText(quiz.title)).toBeVisible()
  })

  it('keeps edits on failure, submits only choices once and displays server feedback', async () => {
    // Arrange
    const pending = pendingResponse()
    const api = mockFetch()
      .mockResolvedValueOnce(jsonResponse({ data: [] }))
      .mockResolvedValueOnce(jsonResponse({ data: quiz }))
      .mockReturnValueOnce(pending.response)
      .mockResolvedValueOnce(
        jsonResponse({
          data: {
            quizId: 8,
            correctAnswers: 1,
            totalQuestions: 2,
            answers: [
              {
                questionId: 12,
                selectedOptionId: 30,
                correctOptionId: 30,
                isCorrect: true,
                explanation: 'Altcoin excludes Bitcoin.',
              },
              {
                questionId: 11,
                selectedOptionId: 22,
                correctOptionId: 21,
                isCorrect: false,
                explanation: 'Prices are not guaranteed.',
              },
            ],
          },
        }),
      )
    const { user } = await renderPage('/learn')
    await user.click(screen.getByRole('tab', { name: 'Quiz' }))
    await user.click(await screen.findByRole('button', { name: 'Start quiz' }))
    // Act
    expect(button('Next')).toBeDisabled()
    await user.click(radio('Transactions in linked blocks'))
    await user.click(button('Next'))
    expect(button('Submit quiz')).toBeDisabled()
    await user.click(radio('A cryptocurrency other than Bitcoin'))
    await user.click(button('Previous'))
    expect(radio('Transactions in linked blocks')).toBeChecked()
    await user.click(radio('Guaranteed future prices'))
    await user.click(button('Next'))
    expect(radio('A cryptocurrency other than Bitcoin')).toBeChecked()
    await user.dblClick(button('Submit quiz'))
    // Assert
    expect(api).toHaveBeenCalledTimes(3)
    expect(api).toHaveBeenLastCalledWith(
      '/api/learning/quizzes/8/submissions',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({
          answers: [
            { questionId: 11, selectedOptionId: 22 },
            { questionId: 12, selectedOptionId: 30 },
          ],
        }),
      }),
    )
    pending.finish(jsonResponse({}, 400))
    expect(
      await screen.findByText(/Please check your quiz answers/),
    ).toBeVisible()
    expect(radio('A cryptocurrency other than Bitcoin')).toBeChecked()
    await user.click(button('Try again'))
    expect(await screen.findByText(/1\/2.*50%/)).toBeVisible()
    expect(
      screen.getByText('Correct answer: Transactions in linked blocks'),
    ).toBeVisible()
    expect(screen.getByText('Prices are not guaranteed.')).toBeVisible()
    await user.click(button('Back to lessons'))
    expect(await screen.findByText(/No lessons/)).toBeVisible()
  })
})
