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

it('takes the five-question quiz from the final lesson, reviews feedback and retries', async ({
  page,
}) => {
  // Arrange the public question data separately from the grading response.
  await serveLearning(page)
  const [seed]: {
    slug: string
    title: string
    questions: {
      text: string
      explanation: string
      options: { text: string; isCorrect: boolean }[]
    }[]
  }[] = JSON.parse(readSeed('quizzes.json'))
  const questions = seed.questions.map((question, index) => ({
    id: index + 1,
    text: question.text,
    options: question.options.map((option, i) => ({
      id: index * 10 + i + 1,
      text: option.text,
    })),
  }))
  const answers = questions.map((question, index) => {
    const source = seed.questions[index]
    const correct = source.options.findIndex((option) => option.isCorrect)
    const selected = index === 0 ? 1 : correct
    return {
      questionId: question.id,
      selectedOptionId: question.options[selected].id,
      correctOptionId: question.options[correct].id,
      isCorrect: index !== 0,
      explanation: source.explanation,
    }
  })
  await page.route('**/api/learning/quizzes/crypto-basics', (route) =>
    route.fulfill({
      json: { data: { id: 7, slug: seed.slug, title: seed.title, questions } },
    }),
  )
  await page.route('**/api/learning/quizzes/7/submissions', (route) =>
    route.fulfill({
      json: {
        data: { quizId: 7, totalQuestions: 5, correctAnswers: 4, answers },
      },
    }),
  )
  // Act
  await page.goto('/learn/risks-and-scams')
  await page.getByRole('link', { name: 'Take the quiz' }).click()
  await expect(page.getByText(/5 questions/)).toBeVisible()
  await page.getByRole('button', { name: 'Start quiz' }).click()
  for (const [index, question] of questions.entries()) {
    await expect(
      page.getByRole('heading', { name: question.text }),
    ).toBeFocused()
    await page.keyboard.press('Tab')
    await page.keyboard.press('Space')
    const option = question.options.find(
      (item) => item.id === answers[index].selectedOptionId,
    )!
    const radio = page.getByRole('radio', { name: option.text })
    const card = page.locator('label').filter({ has: radio })
    // Click the empty padding, away from the radio and its text.
    await card.click({ position: { x: 6, y: 6 } })
    await expect(radio).toBeChecked()
    await expectPageFits(page)
    await page
      .getByRole('button', {
        name: index === 4 ? 'Submit quiz' : 'Next',
        exact: true,
      })
      .click()
  }
  // Assert
  await expect(page.getByRole('heading', { name: /4\/5.*80%/ })).toBeVisible()
  await expect(page.getByText('Correct', { exact: true })).toHaveCount(4)
  await expect(page.getByText('Incorrect', { exact: true })).toBeVisible()
  for (const answer of answers)
    await expect(page.getByText(answer.explanation)).toBeVisible()
  await expectPageFits(page)
  await page.getByRole('button', { name: 'Retry quiz' }).click()
  await expect(page.getByText('Question 1 of 5')).toBeVisible()
  await expect(page.getByRole('radio', { checked: true })).toHaveCount(0)
})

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

it('retries a failed lesson save and restores completion after reload', async ({
  page,
}) => {
  await serveLearning(page)
  let attempts = 0
  await page.route('**/api/me', (route) =>
    route.fulfill({ json: { data: { id: 'A' } } }),
  )
  await page.route('**/api/auth/antiforgery', (route) =>
    route.fulfill({
      json: { data: { headerName: 'X-Test', requestToken: 'token' } },
    }),
  )
  await page.route('**/api/me/progress', (route) =>
    route.fulfill({
      json: {
        data: {
          completedLessonIds: attempts >= 2 ? [lessons[0].id] : [],
          completedQuizIds: [],
        },
      },
    }),
  )
  await page.route('**/api/me/progress/lessons/' + lessons[0].id, (route) => {
    expect(route.request().method()).toBe('PUT')
    expect(route.request().headers()['x-test']).toBe('token')
    return route.fulfill({ status: ++attempts === 1 ? 503 : 204 })
  })
  await page.goto('/learn/' + lessons[0].slug)
  const save = page.getByRole('button', { name: 'Mark as completed' })
  await save.click()
  await expect(page.getByText(/Could not save your progress/)).toBeVisible()
  await save.click()
  await expect(page.getByText('Lesson completed')).toBeVisible()
  await page.getByRole('link', { name: 'Back to all lessons' }).click()
  await expect(page.getByText('1 of 6 lessons completed')).toBeVisible()
  await page.reload()
  await expect(page.getByText(/Lesson 01 · Completed/i)).toBeVisible()
  await expectPageFits(page)
})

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
    const back = index === 0 ? /All lessons/ : /Previous lesson/
    await expect(page.getByRole('link', { name: back })).toHaveAttribute(
      'href',
      index === 0 ? '/learn' : '/learn/' + lessons[index - 1].slug,
    )
    const footer = page.getByRole('navigation', { name: 'Lesson navigation' })
    await expect(footer.getByRole('link')).toHaveCount(2)
    await expect(footer.getByRole('link').first()).toHaveText(
      'Back to all lessons',
    )
    await expect(footer.getByRole('link').last()).toContainText(
      index === lessons.length - 1 ? 'Take the quiz' : 'Next lesson',
    )
    await expect(
      page.getByRole('heading', { name: 'Key takeaways' }),
    ).toBeVisible()
    await expectPageFits(page)
  }
  // Assert
  await expect(page.getByRole('link', { name: /Next lesson/ })).toHaveCount(0)
  await page.getByRole('link', { name: 'Back to all lessons' }).click()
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
