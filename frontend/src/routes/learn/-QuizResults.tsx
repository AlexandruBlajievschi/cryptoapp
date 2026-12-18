import { Button, Group, Paper, Stack, Text, Title } from '@mantine/core'
import { IconCircleCheck, IconCircleX } from '@tabler/icons-react'
import type { Quiz, QuizResult } from '../../types/learning'

type Props = {
  quiz: Quiz
  result: QuizResult
  onRetry: () => void
  onBack: () => void
}

export function QuizResults({ quiz, result, onRetry, onBack }: Props) {
  const percentage = Math.round(
    (result.correctAnswers / result.totalQuestions) * 100,
  )
  return (
    <Stack>
      <Title
        order={2}
        tabIndex={-1}
        ref={(node) => {
          node?.focus()
        }}
      >
        Score: {result.correctAnswers}/{result.totalQuestions} — {percentage}%
      </Title>
      {quiz.questions.map((question) => {
        const feedback = result.answers.find(
          (answer) => answer.questionId === question.id,
        )!
        const selected = question.options.find(
          (option) => option.id === feedback.selectedOptionId,
        )
        const correct = question.options.find(
          (option) => option.id === feedback.correctOptionId,
        )
        const Icon = feedback.isCorrect ? IconCircleCheck : IconCircleX
        return (
          <Paper key={question.id} withBorder radius="md" p="md">
            <Stack gap="xs">
              <Group gap="xs" c={feedback.isCorrect ? 'teal.8' : 'red.8'}>
                <Icon aria-hidden size={20} />
                <Text fw={700}>
                  {feedback.isCorrect ? 'Correct' : 'Incorrect'}
                </Text>
              </Group>
              <Title order={3} size="h4">
                {question.text}
              </Title>
              <Text>Your answer: {selected?.text}</Text>
              {!feedback.isCorrect && (
                <Text fw={600}>Correct answer: {correct?.text}</Text>
              )}
              <Text>{feedback.explanation}</Text>
            </Stack>
          </Paper>
        )
      })}
      <Group>
        <Button color="blue.8" onClick={onRetry}>
          Retry quiz
        </Button>
        <Button variant="light" onClick={onBack}>
          Back to lessons
        </Button>
      </Group>
    </Stack>
  )
}
