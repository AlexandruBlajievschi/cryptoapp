import { antiforgeryHeaders } from './auth'
import { postJson } from '../lib/http'
import type { Quiz, QuizAnswer, QuizResult } from '../types/learning'

export async function submitQuiz(
  quiz: Quiz,
  answers: QuizAnswer[],
  signedIn = false,
): Promise<QuizResult> {
  const response = await postJson<{ data: QuizResult }>(
    '/api/learning/quizzes/' + quiz.id + '/submissions',
    { answers },
    undefined,
    signedIn ? await antiforgeryHeaders() : undefined,
  )
  const result = response?.data
  if (
    result?.quizId !== quiz.id ||
    result.totalQuestions !== quiz.questions.length ||
    !Number.isInteger(result.correctAnswers) ||
    result.correctAnswers < 0 ||
    result.correctAnswers > result.totalQuestions ||
    !Array.isArray(result.answers) ||
    result.answers.length !== result.totalQuestions
  )
    throw new Error('Invalid quiz result')

  for (const question of quiz.questions) {
    const feedback = result.answers.find(
      (item) => item.questionId === question.id,
    )
    if (
      !feedback ||
      typeof feedback.isCorrect !== 'boolean' ||
      !feedback.explanation?.trim() ||
      !question.options.some(
        (option) => option.id === feedback.correctOptionId,
      ) ||
      !answers.some(
        (answer) =>
          answer.questionId === question.id &&
          answer.selectedOptionId === feedback.selectedOptionId,
      )
    )
      throw new Error('Invalid quiz feedback')
  }
  return result
}
