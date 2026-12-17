import { describe, expect, it } from 'vitest'
import { getGlossary } from '../../src/api/getGlossary'
import { getLesson } from '../../src/api/getLesson'
import { getLessons } from '../../src/api/getLessons'
import { mockFetch, jsonResponse } from '../support/api'

describe('Learning API', () => {
  it('rejects a response belonging to another lesson', async () => {
    // Arrange
    mockFetch().mockResolvedValueOnce(
      jsonResponse({
        data: {
          id: 3,
          slug: 'exchanges',
          title: 'Exchanges',
          sortOrder: 5,
          content: 'Example',
        },
      }),
    )
    // Act
    const request = getLesson('blockchain')
    // Assert
    await expect(request).rejects.toThrow('Invalid lesson')
  })
  it('rejects a broken list instead of showing an empty curriculum', async () => {
    // Arrange
    mockFetch().mockResolvedValueOnce(jsonResponse({ data: null }))
    // Act
    const request = getLessons()
    // Assert
    await expect(request).rejects.toThrow('Invalid lesson list')
  })
  it('rejects a glossary term without a definition', async () => {
    // Arrange
    mockFetch().mockResolvedValueOnce(
      jsonResponse({ data: [{ id: 1, term: 'Hash' }] }),
    )
    // Act
    const request = getGlossary()
    // Assert
    await expect(request).rejects.toThrow('Invalid glossary')
  })
})
