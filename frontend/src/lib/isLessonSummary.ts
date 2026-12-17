import type { LessonSummary } from '../types/learning'

export function isLessonSummary(item: LessonSummary) {
  return (
    Number.isInteger(item?.id) &&
    typeof item.slug === 'string' &&
    /^[a-z0-9-]+$/.test(item.slug) &&
    typeof item.title === 'string' &&
    item.title.trim().length > 0 &&
    Number.isInteger(item.sortOrder)
  )
}
