import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import type { Page } from '@playwright/test'
import { expect, it } from './support/browserTest'

function readSeed(name: string) {
  return readFileSync(
    join(process.cwd(), '../backend/Features/Learning/SeedData', name),
    'utf8',
  ).replace(/^\uFEFF/, '')
}
const manifest: {
  slug: string
  title: string
  sortOrder: number
  contentFile: string
}[] = JSON.parse(readSeed('lessons.json'))
const lessons = manifest.map(({ slug, title, sortOrder }, index) => ({
  id: index + 1,
  slug,
  title,
  sortOrder,
}))
const terms: { term: string; definition: string }[] = JSON.parse(
  readSeed('glossary.json'),
)

async function serveLearning(page: Page) {
  await page.route('**/api/learning/**', (route) => {
    const path = new URL(route.request().url()).pathname
    if (path === '/api/learning/lessons')
      return route.fulfill({ json: { data: lessons } })
    if (path === '/api/learning/glossary')
      return route.fulfill({
        json: {
          data: terms
            .map((term, index) => ({ ...term, id: index + 1 }))
            .sort((a, b) => a.term.localeCompare(b.term)),
        },
      })
    const index = lessons.findIndex(
      (lesson) => path === '/api/learning/lessons/' + lesson.slug,
    )
    if (index < 0) return route.fulfill({ status: 404, json: {} })
    return route.fulfill({
      json: {
        data: {
          ...lessons[index],
          content: readSeed(manifest[index].contentFile),
        },
      },
    })
  })
}

async function expectPageFits(page: Page) {
  expect(
    await page.evaluate(
      () => document.documentElement.scrollWidth <= window.innerWidth,
    ),
  ).toBe(true)
}

it('reads all six lessons in order and returns to the overview', async ({
  page,
}) => {
  // Arrange
  await serveLearning(page)
  await page.goto('/learn')
  await expect(page.getByRole('link', { name: /Lesson 0/ })).toHaveCount(6)
  await expectPageFits(page)
  // Act
  await page.getByRole('link', { name: 'Start learning' }).click()
  for (const [index, lesson] of lessons.entries()) {
    if (index > 0) await page.getByRole('link', { name: /Next lesson/ }).click()
    await expect(
      page.getByRole('heading', { name: lesson.title, exact: true }),
    ).toBeVisible()
    await expect(page.getByText(`Lesson ${index + 1} of 6`)).toBeVisible()
    await expect(
      page.getByRole('heading', { name: 'Key takeaways' }),
    ).toBeVisible()
    await expectPageFits(page)
  }
  // Assert
  await expect(page.getByRole('link', { name: /Next lesson/ })).toHaveCount(0)
  await page.getByRole('link', { name: /Back to lessons/ }).click()
  await expect(
    page.getByRole('heading', { name: 'Learn crypto' }),
  ).toBeVisible()
})

it('preserves reading position on glossary lookup and supports previous lesson after reload', async ({
  page,
}) => {
  // Arrange
  await serveLearning(page)
  await page.goto('/learn')
  await page.getByRole('link', { name: /Lesson 02/ }).click()
  await expect(page).toHaveURL(/learn\/blockchain$/)
  await page.reload()
  await page.getByRole('heading', { name: 'Example' }).scrollIntoViewIfNeeded()
  const position = await page.evaluate(() => window.scrollY)
  // Act
  await page.getByRole('button', { name: 'Glossary' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Search glossary').fill('hash')
  await dialog.getByRole('button', { name: 'Hash' }).click()
  await expect(
    dialog.getByText(terms.find((item) => item.term === 'Hash')!.definition),
  ).toBeVisible()
  await expectPageFits(page)
  await page.keyboard.press('Escape')
  // Assert
  await expect(dialog).toBeHidden()
  await expect.poll(() => page.evaluate(() => window.scrollY)).toBe(position)
  await page.getByRole('link', { name: /Previous lesson/ }).click()
  await expect(
    page.getByRole('heading', { name: 'What is crypto?' }),
  ).toBeVisible()
  await expect(page.getByRole('link', { name: /Previous lesson/ })).toHaveCount(
    0,
  )
})

it('opens the glossary by keyboard at tablet width and browses all terms', async ({
  page,
}) => {
  // Arrange
  await page.setViewportSize({ width: 768, height: 960 })
  await serveLearning(page)
  await page.goto('/learn')
  await expect(page.getByRole('link', { name: /Lesson 02/ })).toBeVisible()
  await expectPageFits(page)
  // Act
  await page.getByRole('tab', { name: 'Lessons' }).press('ArrowRight')
  // Assert
  await expect(page.getByText('25 of 25 terms')).toBeVisible()
  await expect(page.getByRole('tabpanel').getByRole('button')).toHaveCount(25)
  await expectPageFits(page)
})
