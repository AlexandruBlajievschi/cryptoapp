import { useEffect } from 'react'
import { createLazyFileRoute, Link } from '@tanstack/react-router'
import { useQuery } from '@tanstack/react-query'
import { useDisclosure } from '@mantine/hooks'
import {
  Anchor,
  Button,
  Divider,
  Drawer,
  Group,
  Paper,
  Progress,
  Stack,
  Text,
  Title,
} from '@mantine/core'
import { IconBooks } from '@tabler/icons-react'
import Markdown from 'react-markdown'
import { HttpError } from '../../../lib/http'
import { LessonCompletion } from '../-LessonCompletion'
import { Glossary } from '../-Glossary'
import { QueryStatus } from '../-QueryStatus'
import { getLesson } from '../../../api/getLesson'
import { getLessons } from '../../../api/getLessons'

export const Route = createLazyFileRoute('/learn/$slug')({
  component: LessonPage,
})

const sectionColors: Record<string, string> = {
  'Learning goal': 'blue',
  Example: 'indigo',
  'Key takeaways': 'teal',
  'Common misconception': 'orange',
}

function LessonPage() {
  const { slug } = Route.useParams()
  const lessons = useQuery({
    queryKey: ['learning', 'lessons'],
    queryFn: ({ signal }) => getLessons(signal),
    staleTime: 60_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  })
  const lesson = useQuery({
    queryKey: ['learning', 'lesson', slug],
    queryFn: ({ signal }) => getLesson(slug, signal),
    staleTime: 60_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  })
  const [opened, drawer] = useDisclosure(false)
  const list = lessons.data ?? []
  const index = list.findIndex((item) => item.slug === slug)
  const previous = list[index - 1]
  const next = list[index + 1]
  const missing =
    lesson.error instanceof HttpError && lesson.error.status === 404

  useEffect(() => {
    window.scrollTo(0, 0)
  }, [slug])

  return (
    <Stack maw={760} mx="auto" gap="lg" c="dark.8">
      <Group
        justify="space-between"
        pos="sticky"
        top={0}
        bg="white"
        py="sm"
        style={{ zIndex: 2 }}
        gap="xs"
      >
        {previous ? (
          <Anchor
            renderRoot={(props) => (
              <Link
                {...props}
                to="/learn/$slug"
                params={{ slug: previous.slug }}
              />
            )}
            fw={600}
          >
            ← Previous lesson
          </Anchor>
        ) : (
          <Anchor component={Link} to="/learn" fw={600}>
            ← All lessons
          </Anchor>
        )}
        <Button
          variant="light"
          leftSection={<IconBooks size={18} aria-hidden />}
          onClick={drawer.open}
        >
          Glossary
        </Button>
      </Group>
      <Drawer
        opened={opened}
        onClose={drawer.close}
        title="Glossary"
        position="right"
        size="min(100%, 28rem)"
        closeButtonProps={{ 'aria-label': 'Close glossary' }}
      >
        <Glossary />
      </Drawer>
      <div aria-live="polite">
        {missing ? (
          <Paper withBorder p="lg" radius="md">
            <Title order={1}>Lesson not found</Title>
            <Text>Return to all lessons to choose another topic.</Text>
          </Paper>
        ) : (
          <>
            <QueryStatus query={lesson} label="lesson" />
            {lesson.data && (
              <Stack gap="lg">
                <QueryStatus query={lessons} label="lesson list" />
                {index >= 0 && (
                  <Stack gap="xs">
                    <Text size="xs" c="teal.8" fw={700} tt="uppercase" lts={1}>
                      Lesson {index + 1} of {list.length}
                    </Text>
                    <Progress
                      color="teal"
                      value={(100 * (index + 1)) / list.length}
                      aria-label="Lesson position"
                    />
                  </Stack>
                )}
                <Stack component="article" gap="md" fz={17} lh={1.75}>
                  <Title order={1} fz={{ base: 28, sm: 36 }} lts={-1}>
                    {lesson.data.title}
                  </Title>
                  <Markdown
                    skipHtml
                    allowedElements={[
                      'h2',
                      'h3',
                      'p',
                      'ul',
                      'ol',
                      'li',
                      'strong',
                      'em',
                      'code',
                      'blockquote',
                      'br',
                    ]}
                    unwrapDisallowed
                    components={{
                      h2: ({ children }) => {
                        const color = sectionColors[String(children)]
                        return color ? (
                          <Title
                            order={2}
                            size="h5"
                            w="fit-content"
                            mt="md"
                            px="sm"
                            py={6}
                            bdrs="sm"
                            c={color + '.9'}
                            bg={color + '.0'}
                          >
                            {children}
                          </Title>
                        ) : (
                          <Title order={2} mt="md" size="h3">
                            {children}
                          </Title>
                        )
                      },
                      p: ({ children }) => (
                        <Text fz="inherit" lh="inherit">
                          {children}
                        </Text>
                      ),
                    }}
                  >
                    {lesson.data.content}
                  </Markdown>
                </Stack>
                <Divider />
                <LessonCompletion key={lesson.data.id} lessonId={lesson.data.id} />
                <Group
                  component="nav"
                  aria-label="Lesson navigation"
                  justify="space-between"
                >
                  <Button
                    renderRoot={(props) => <Link {...props} to="/learn" />}
                    variant="light"
                  >
                    Back to all lessons
                  </Button>
                  {index >= 0 && !next && (
                    <Button
                      renderRoot={(props) => (
                        <Link {...props} to="/learn" hash="quiz" />
                      )}
                      color="blue.8"
                      ml="auto"
                    >
                      Take the quiz
                    </Button>
                  )}
                  {index >= 0 && next && (
                    <Anchor
                      renderRoot={(props) => (
                        <Link
                          {...props}
                          to="/learn/$slug"
                          params={{ slug: next.slug }}
                        />
                      )}
                      fw={600}
                      ml="auto"
                      ta="right"
                    >
                      Next lesson →
                      <Text
                        component="span"
                        display="block"
                        size="sm"
                        c="dimmed"
                      >
                        {next.title}
                      </Text>
                    </Anchor>
                  )}
                </Group>
              </Stack>
            )}
          </>
        )}
      </div>
    </Stack>
  )
}
