import { getJson } from '../lib/http'
import type { Quiz } from '../types/learning'

export async function getQuiz(
  slug: string,
  signal?: AbortSignal,
): Promise<Quiz> {
  const response = await getJson<{ data: Quiz }>(
    '/api/learning/quizzes/' + encodeURIComponent(slug),
    signal,
  )
  const quiz = response?.data
  if (
    !Number.isInteger(quiz?.id) ||
    quiz.slug !== slug ||
    !quiz.title?.trim() ||
    !Array.isArray(quiz.questions) ||
    !quiz.questions.length ||
    !quiz.questions.every(
      (question) =>
        Number.isInteger(question?.id) &&
        question.text?.trim() &&
        Array.isArray(question.options) &&
        question.options.length > 0 &&
        question.options.every(
          (option) => Number.isInteger(option?.id) && option.text?.trim(),
        ),
    )
  )
    throw new Error('Invalid quiz')
  return quiz
}
