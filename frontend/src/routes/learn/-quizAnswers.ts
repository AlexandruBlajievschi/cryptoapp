import type { Quiz, QuizAnswer } from '../../types/learning'

export function collectAnswers(quiz: Quiz, selections: Record<number, number>) {
  const answers: QuizAnswer[] = []
  for (const question of quiz.questions) {
    const selectedOptionId = selections[question.id]
    if (selectedOptionId === undefined) return null
    answers.push({ questionId: question.id, selectedOptionId })
  }
  return answers
}
