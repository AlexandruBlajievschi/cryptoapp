import { act, screen, waitFor } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import { sessionKey } from '../../src/lib/useSession'
import { freePlan, jsonResponse } from '../support/api'
import { renderPage } from '../support/renderPage'
import { quiz } from '../support/quiz'

const lesson = { id: 4, title: 'Blockchain', slug: 'blockchain', sortOrder: 1 }

it('refreshes learning progress on focus only after five minutes', async () => {
  const progress = vi.fn(() =>
    jsonResponse({
      data: { completedLessonIds: [], completedQuizIds: [] },
    }),
  )
  vi.stubGlobal('fetch', async (url: string) => {
    if (url === '/api/me') return jsonResponse({ data: { id: 'A' } })
    if (url === '/api/billing/entitlements')
      return jsonResponse({ data: freePlan })
    if (url === '/api/learning/lessons') return jsonResponse({ data: [lesson] })
    if (url === '/api/me/progress') return progress()
    throw new Error(url)
  })
  await renderPage('/learn')
  await screen.findByText('0 of 1 lessons completed')
  const start = Date.now()
  const clock = vi.spyOn(Date, 'now')
  try {
    clock.mockReturnValue(start + 290_000)
    await act(async () => {
      window.dispatchEvent(new Event('visibilitychange'))
    })
    expect(progress).toHaveBeenCalledTimes(1)
    clock.mockReturnValue(start + 301_000)
    await act(async () => {
      window.dispatchEvent(new Event('visibilitychange'))
    })
    await waitFor(() => expect(progress).toHaveBeenCalledTimes(2))
  } finally {
    clock.mockRestore()
  }
})

it('discards private progress on account changes and logout', async () => {
  let id: string | null = 'A'
  vi.stubGlobal('fetch', async (url: string) => {
    if (url === '/api/billing/entitlements')
      return jsonResponse({ data: freePlan })
    if (url === '/api/me')
      return id ? jsonResponse({ data: { id } }) : jsonResponse({}, 401)
    if (url === '/api/learning/lessons') return jsonResponse({ data: [lesson] })
    if (url === '/api/me/progress')
      return jsonResponse({
        data: {
          completedLessonIds: id === 'A' ? [4] : [],
          completedQuizIds: [],
        },
      })
    throw new Error(url)
  })
  const { queryClient } = await renderPage('/learn')
  expect(await screen.findByText('1 of 1 lessons completed')).toBeVisible()
  id = 'B'
  await act(async () => {
    await queryClient.invalidateQueries({ queryKey: sessionKey })
  })
  expect(await screen.findByText('0 of 1 lessons completed')).toBeVisible()
  await waitFor(() =>
    expect(queryClient.getQueryData(['progress', 'A'])).toBeUndefined(),
  )
  id = null
  await act(async () => {
    await queryClient.invalidateQueries({ queryKey: sessionKey })
  })
  expect(
    await screen.findByText('Sign in to save your progress.'),
  ).toBeVisible()
  await waitFor(() =>
    expect(queryClient.getQueryData(['progress', 'B'])).toBeUndefined(),
  )
})

it('refreshes quiz completion after an authenticated submission without reloading', async () => {
  let saved = false
  vi.stubGlobal('fetch', async (url: string, init: RequestInit) => {
    if (url === '/api/billing/entitlements')
      return jsonResponse({ data: freePlan })
    if (url === '/api/me') return jsonResponse({ data: { id: 'A' } })
    if (url === '/api/learning/lessons') return jsonResponse({ data: [lesson] })
    if (url === '/api/learning/quizzes/crypto-basics')
      return jsonResponse({ data: quiz })
    if (url === '/api/me/progress')
      return jsonResponse({
        data: {
          completedLessonIds: [],
          completedQuizIds: saved ? [quiz.id] : [],
        },
      })
    if (url === '/api/auth/antiforgery')
      return jsonResponse({
        data: { headerName: 'X-Test', requestToken: 'token' },
      })
    if (url === '/api/learning/quizzes/8/submissions') {
      expect(init.headers).toMatchObject({ 'X-Test': 'token' })
      saved = true
      return jsonResponse({
        data: {
          quizId: quiz.id,
          correctAnswers: 2,
          totalQuestions: 2,
          answers: quiz.questions.map((q) => ({
            questionId: q.id,
            selectedOptionId: q.options[0].id,
            correctOptionId: q.options[0].id,
            isCorrect: true,
            explanation: 'Correct choice.',
          })),
        },
      })
    }
    throw new Error(url)
  })
  const { user } = await renderPage('/learn#quiz')
  await user.click(await screen.findByRole('button', { name: 'Start quiz' }))
  for (const [i, q] of quiz.questions.entries()) {
    await user.click(screen.getByRole('radio', { name: q.options[0].text }))
    await user.click(
      screen.getByRole('button', { name: i === 0 ? 'Next' : 'Submit quiz' }),
    )
  }
  expect(await screen.findByText('Quiz completed')).toBeVisible()
})
