import { describe, expect, it } from 'vitest'
import { collectAnswers } from '../../src/routes/learn/-quizAnswers'
import { getQuiz } from '../../src/api/getQuiz'
import { submitQuiz } from '../../src/api/submitQuiz'
import { quiz } from '../support/quiz'
import { mockFetch, jsonResponse } from '../support/api'

describe('Quiz answers', () => {
  it('requires a choice for every question', () => {
    expect(collectAnswers(quiz, { 11: 21 })).toBeNull()
  })
  it('pairs each selection with the question ID in quiz order', () => {
    expect(collectAnswers(quiz, { 12: 30, 11: 22 })).toEqual([
      { questionId: 11, selectedOptionId: 22 },
      { questionId: 12, selectedOptionId: 30 },
    ])
  })
  it('rejects an empty quiz', async () => {
    mockFetch().mockResolvedValueOnce(
      jsonResponse({ data: { ...quiz, questions: [] } }),
    )
    await expect(getQuiz(quiz.slug)).rejects.toThrow('Invalid quiz')
  })
  it('rejects a score without feedback', async () => {
    mockFetch().mockResolvedValueOnce(
      jsonResponse({
        data: { quizId: 8, correctAnswers: 2, totalQuestions: 2, answers: [] },
      }),
    )
    await expect(
      submitQuiz(quiz, collectAnswers(quiz, { 11: 21, 12: 30 })!),
    ).rejects.toThrow('Invalid quiz result')
  })
})
