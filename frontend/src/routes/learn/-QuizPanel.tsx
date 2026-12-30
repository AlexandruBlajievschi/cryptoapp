import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  Button,
  Group,
  Paper,
  Progress,
  Radio,
  Stack,
  Text,
  Title,
} from '@mantine/core'
import { getQuiz } from '../../api/getQuiz'
import { submitQuiz } from '../../api/submitQuiz'
import { HttpError } from '../../lib/http'
import { recheckSession } from '../../lib/useSession'
import type { Quiz, QuizAnswer } from '../../types/learning'
import { collectAnswers } from './-quizAnswers'
import { useProgress } from './-useProgress'
import { QuizResults } from './-QuizResults'
import { QueryStatus } from './-QueryStatus'

export function QuizPanel({ onBack }: { onBack: () => void }) {
  const quiz = useQuery({
    queryKey: ['learning', 'quizzes', 'crypto-basics'],
    queryFn: ({ signal }) => getQuiz('crypto-basics', signal),
    networkMode: 'always',
    staleTime: 60_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  })
  if (!quiz.data) return <QueryStatus query={quiz} label="quiz" />
  return <QuizAttempt quiz={quiz.data} onBack={onBack} />
}

function focusQuestion(node: HTMLHeadingElement | null) {
  node?.focus()
}

function QuizAttempt({ quiz, onBack }: { quiz: Quiz; onBack: () => void }) {
  const client = useQueryClient()
  const [index, setIndex] = useState<number | null>(null)
  const [selections, setSelections] = useState<Record<number, number>>({})
  const { userId, progress, refresh } = useProgress()
  const completed = progress.data?.completedQuizIds.includes(quiz.id)
  const submission = useMutation({
    mutationFn: (answers: QuizAnswer[]) => submitQuiz(quiz, answers, !!userId),
    onError: (error) => {
      if (userId && error instanceof HttpError && error.status === 401)
        void recheckSession(client)
    },
    onSuccess: () => {
      void refresh()
    },
    // Show retry immediately if offline, instead of queuing an attempt.
    networkMode: 'always',
    retry: false,
  })
  const count = quiz.questions.length

  function start() {
    submission.reset()
    setSelections({})
    setIndex(0)
  }

  if (index === null)
    return (
      <Paper withBorder radius="md" p="lg">
        <Stack align="flex-start">
          <Title order={2}>{quiz.title}</Title>
          {completed && (
            <Text fw={700} c="teal.8">
              Quiz completed
            </Text>
          )}
          <Text>
            {count} questions. Choose one answer per question and get feedback
            after you submit.
          </Text>
          <Button color="blue.8" onClick={start}>
            Start quiz
          </Button>
        </Stack>
      </Paper>
    )

  if (submission.data)
    return (
      <>
        {completed && (
          <Text role="status" fw={700} c="teal.8">
            Quiz completed
          </Text>
        )}
        <QuizResults
          quiz={quiz}
          result={submission.data}
          onRetry={start}
          onBack={onBack}
        />
      </>
    )

  const question = quiz.questions[index]
  const selected = selections[question.id]
  const answers = collectAnswers(quiz, selections)
  const validationError =
    submission.error instanceof HttpError && submission.error.status === 400

  return (
    <Paper withBorder radius="md" p={{ base: 'md', sm: 'xl' }}>
      <Stack>
        <Text fw={700} c="teal.8">
          Question {index + 1} of {count}
        </Text>
        <Progress
          aria-label="Quiz progress"
          value={((index + 1) / count) * 100}
          color="teal"
        />
        <Title
          order={2}
          size="h3"
          key={question.id}
          tabIndex={-1}
          ref={focusQuestion}
        >
          {question.text}
        </Title>
        <Radio.Group
          aria-label={question.text}
          value={selected?.toString() ?? ''}
          onChange={(value) => {
            submission.reset()
            setSelections({ ...selections, [question.id]: Number(value) })
          }}
        >
          <Stack gap="sm">
            {question.options.map((option) => (
              <Paper
                component="label"
                key={option.id}
                style={{ cursor: submission.isPending ? 'default' : 'pointer' }}
                withBorder
                p="md"
                radius="md"
                bg={selected === option.id ? 'blue.0' : undefined}
              >
                <Group wrap="nowrap" gap="sm">
                  <Radio
                    value={String(option.id)}
                    disabled={submission.isPending}
                  />
                  <Text component="span" size="sm">
                    {option.text}
                  </Text>
                </Group>
              </Paper>
            ))}
          </Stack>
        </Radio.Group>
        {submission.isError && (
          <Alert
            color="red"
            title={
              validationError
                ? 'Please check your quiz answers.'
                : 'Could not submit quiz'
            }
          >
            Your answers are still here. Review them or try again.
          </Alert>
        )}
        <Group justify="space-between">
          {index > 0 && (
            <Button
              variant="light"
              disabled={submission.isPending}
              onClick={() => {
                submission.reset()
                setIndex(index - 1)
              }}
            >
              Previous
            </Button>
          )}
          {index + 1 < count ? (
            <Button
              ml="auto"
              color="blue.8"
              disabled={selected === undefined}
              onClick={() => setIndex(index + 1)}
            >
              Next
            </Button>
          ) : (
            <Button
              ml="auto"
              color="blue.8"
              loading={submission.isPending}
              disabled={!answers || submission.isPending}
              onClick={() => {
                if (answers && !submission.isPending) submission.mutate(answers)
              }}
            >
              {submission.isError ? 'Try again' : 'Submit quiz'}
            </Button>
          )}
        </Group>
      </Stack>
    </Paper>
  )
}
