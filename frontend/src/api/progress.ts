import { getJson, putJson } from '../lib/http'
import { antiforgeryHeaders } from './auth'

type LearningProgress = {
  completedLessonIds: number[]
  completedQuizIds: number[]
}

export async function getProgress(signal: AbortSignal) {
  const { data } = await getJson<{ data: LearningProgress }>(
    '/api/me/progress',
    signal,
  )
  for (const ids of [data.completedLessonIds, data.completedQuizIds]) {
    if (!Array.isArray(ids) || !ids.every(Number.isInteger))
      throw new Error('Invalid learning progress')
  }
  return data
}

export async function completeLesson(lessonId: number) {
  return putJson(
    '/api/me/progress/lessons/' + lessonId,
    undefined,
    undefined,
    await antiforgeryHeaders(),
  )
}
