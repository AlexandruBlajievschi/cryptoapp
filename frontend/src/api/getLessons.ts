import { getJson } from '../lib/http'
import { isLessonSummary } from '../lib/isLessonSummary'
import type { LessonSummary } from '../types/learning'

export async function getLessons(
  signal?: AbortSignal,
): Promise<LessonSummary[]> {
  const response = await getJson<{ data: LessonSummary[] }>(
    '/api/learning/lessons',
    signal,
  )
  if (!Array.isArray(response?.data) || !response.data.every(isLessonSummary)) {
    throw new Error('Invalid lesson list')
  }
  return response.data
}
