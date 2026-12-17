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
