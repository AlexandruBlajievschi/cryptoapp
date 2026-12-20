import { createLazyFileRoute, Link, useLocation } from '@tanstack/react-router'
import { useQuery } from '@tanstack/react-query'
import {
  Button,
  Group,
  NavLink,
  Paper,
  Progress,
  SimpleGrid,
  Stack,
  Tabs,
  Text,
  ThemeIcon,
  Title,
} from '@mantine/core'
import {
  IconArrowRight,
  IconBook,
  IconBooks,
  IconClipboardCheck,
  IconCoinBitcoin,
  IconCoins,
  IconExchange,
  IconLink,
  IconShieldCheck,
  IconWallet,
} from '@tabler/icons-react'
import { getLessons } from '../../api/getLessons'
import { QueryStatus } from './-QueryStatus'
import { Glossary } from './-Glossary'
import { useProgress } from './-useProgress'
import { QuizPanel } from './-QuizPanel'

export const Route = createLazyFileRoute('/learn/')({ component: Learn })

const icons: Record<string, typeof IconBook> = {
  'what-is-crypto': IconCoins,
  blockchain: IconLink,
  'bitcoin-vs-altcoins': IconCoinBitcoin,
  'wallets-and-private-keys': IconWallet,
  exchanges: IconExchange,
  'risks-and-scams': IconShieldCheck,
}

function Learn() {
  const hash = useLocation({ select: (location) => location.hash })
  const tab = hash === 'quiz' || hash === 'glossary' ? hash : 'lessons'
  const navigate = Route.useNavigate()
  function changeTab(value: string | null) {
    void navigate({
      hash: value === 'lessons' ? '' : (value ?? ''),
      replace: true,
      resetScroll: false,
    })
  }
  const lessons = useQuery({
    queryKey: ['learning', 'lessons'],
    queryFn: ({ signal }) => getLessons(signal),
    staleTime: 60_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  })
  const first = lessons.data?.[0]
  const { progress, guest } = useProgress()
  const completed = new Set(progress.data?.completedLessonIds)
  const count =
    lessons.data?.filter((item) => completed.has(item.id)).length ?? 0
  return (
    <Stack gap="lg" c="dark.8">
      <Paper
        component="header"
        bg="blue.0"
        radius="md"
        p={{ base: 'md', sm: 'xl' }}
      >
        <Group justify="space-between" gap="lg">
          <Stack gap="xs">
            <Text size="xs" c="teal.8" fw={700} tt="uppercase" lts={1}>
              Crypto fundamentals
            </Text>
            <Title order={1} fz={{ base: 28, sm: 36 }} lts={-1}>
              Learn crypto
            </Title>
            <Text>
              Start with the basics, from how a blockchain works to spotting
              scams.
            </Text>
          </Stack>
          {first && (
            <Button
              renderRoot={(props) => (
                <Link
                  {...props}
                  to="/learn/$slug"
                  params={{ slug: first.slug }}
                />
              )}
              color="blue.8"
              rightSection={<IconArrowRight size={18} aria-hidden />}
            >
              Start learning
            </Button>
          )}
        </Group>
        {guest && (
          <Text mt="md" size="sm">
            Sign in to save your progress.
          </Text>
        )}
        {progress.isError ? (
          <Button
            mt="md"
            variant="light"
            onClick={() => void progress.refetch()}
          >
            Retry loading progress
          </Button>
        ) : progress.data && lessons.data?.length ? (
          <Stack gap="xs" mt="md">
            <Text fw={600}>
              {count} of {lessons.data.length} lessons completed
            </Text>
            <Progress
              aria-label="Lessons completed"
              color="teal.8"
              value={(100 * count) / lessons.data.length}
            />
          </Stack>
        ) : null}
      </Paper>
      <Tabs
        value={tab}
        onChange={changeTab}
        keepMounted={false}
        styles={{ tab: { paddingInline: 8 } }}
      >
        <Tabs.List mb="lg" aria-label="Learning resources">
          <Tabs.Tab
            value="lessons"
            leftSection={<IconBook size={18} aria-hidden />}
          >
            Lessons
          </Tabs.Tab>
          <Tabs.Tab
            value="glossary"
            leftSection={<IconBooks size={18} aria-hidden />}
          >
            Glossary
          </Tabs.Tab>
          <Tabs.Tab
            value="quiz"
            leftSection={<IconClipboardCheck size={18} aria-hidden />}
          >
            Quiz
          </Tabs.Tab>
        </Tabs.List>
        <Tabs.Panel value="lessons">
          <QueryStatus query={lessons} label="lessons" />
          {lessons.data?.length === 0 && (
            <Text role="status">No lessons are available yet.</Text>
          )}
          <SimpleGrid cols={{ base: 1, sm: 2 }} spacing="md">
            {lessons.data?.map((lesson, index) => {
              const Icon = icons[lesson.slug] ?? IconBook
              return (
                <Paper key={lesson.id} withBorder radius="md">
                  <NavLink
                    renderRoot={(props) => (
                      <Link
                        {...props}
                        to="/learn/$slug"
                        params={{ slug: lesson.slug }}
                      />
                    )}
                    p={{ base: 'md', sm: 'lg' }}
                    bdrs="md"
                    leftSection={
                      <ThemeIcon
                        size={44}
                        radius="md"
                        variant="light"
                        color="teal"
                      >
                        <Icon aria-hidden />
                      </ThemeIcon>
                    }
                    rightSection={<IconArrowRight size={20} aria-hidden />}
                    label={
                      <Stack gap={4}>
                        <Text
                          size="xs"
                          fw={700}
                          c="teal.8"
                          tt="uppercase"
                          lts={1}
                        >
                          Lesson {String(index + 1).padStart(2, '0')}
                          {completed.has(lesson.id) && ' · Completed'}
                        </Text>
                        <Title order={2} size="h4">
                          {lesson.title}
                        </Title>
                      </Stack>
                    }
                  />
                </Paper>
              )
            })}
          </SimpleGrid>
        </Tabs.Panel>
        <Tabs.Panel value="glossary">
          <Glossary />
        </Tabs.Panel>
        <Tabs.Panel value="quiz">
          <QuizPanel onBack={() => changeTab('lessons')} />
        </Tabs.Panel>
      </Tabs>
    </Stack>
  )
}
