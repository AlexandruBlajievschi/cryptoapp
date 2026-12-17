import { getJson } from '../lib/http'
import type { GlossaryTerm } from '../types/learning'

export async function getGlossary(
  signal?: AbortSignal,
): Promise<GlossaryTerm[]> {
  const response = await getJson<{ data: GlossaryTerm[] }>(
    '/api/learning/glossary',
    signal,
  )
  if (
    !Array.isArray(response?.data) ||
    !response.data.every(
      (item) =>
        Number.isInteger(item?.id) &&
        typeof item.term === 'string' &&
        item.term.trim() &&
        typeof item.definition === 'string' &&
        item.definition.trim(),
    )
  ) {
    throw new Error('Invalid glossary')
  }
  return response.data
}
