import { getJson } from '../lib/http'
import { isLessonSummary } from '../lib/isLessonSummary'
import type { Lesson } from '../types/learning'

export async function getLesson(
  slug: string,
  signal?: AbortSignal,
): Promise<Lesson> {
  const response = await getJson<{ data: Lesson }>(
    '/api/learning/lessons/' + encodeURIComponent(slug),
    signal,
  )
  const lesson = response?.data
  if (
    !isLessonSummary(lesson) ||
    lesson.slug !== slug ||
    typeof lesson.content !== 'string' ||
    !lesson.content.trim()
  ) {
    throw new Error('Invalid lesson')
  }
  return lesson
}
