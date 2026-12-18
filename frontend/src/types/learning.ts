export type LessonSummary = {
  id: number
  slug: string
  title: string
  sortOrder: number
}

export type Lesson = LessonSummary & { content: string }

export type GlossaryTerm = {
  id: number
  term: string
  definition: string
}

export type Quiz = {
  id: number
  slug: string
  title: string
  questions: {
    id: number
    text: string
    options: { id: number; text: string }[]
  }[]
}

export type QuizAnswer = {
  questionId: number
  selectedOptionId: number
}

export type QuizResult = {
  quizId: number
  correctAnswers: number
  totalQuestions: number
  answers: (QuizAnswer & {
    correctOptionId: number
    isCorrect: boolean
    explanation: string
  })[]
}
