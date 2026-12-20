import { useMutation } from '@tanstack/react-query'
import { Button, Text } from '@mantine/core'
import { completeLesson } from '../../api/progress'
import { useProgress } from './-useProgress'

export function LessonCompletion({ lessonId }: { lessonId: number }) {
  const { userId, guest, progress, refresh } = useProgress()
  const save = useMutation({
    mutationFn: completeLesson,
    networkMode: 'always',
    onSuccess: refresh,
    onError: refresh,
  })
  if (guest) return <Text>Sign in to save your progress.</Text>
  if (!userId) return null
  if (progress.isError)
    return (
      <Button variant="light" onClick={() => void progress.refetch()}>
        Retry loading progress
      </Button>
    )
  if (!progress.data) return <Text>Checking progress…</Text>
  if (progress.data.completedLessonIds.includes(lessonId))
    return (
      <Text fw={700} c="teal.8" role="status">
        Lesson completed
      </Text>
    )
  return (
    <>
      {save.isError && (
        <Text role="alert" c="red.8">
          Could not save your progress. Try again.
        </Text>
      )}
      <Button
        color="teal.9"
        loading={save.isPending}
        onClick={() => save.mutate(lessonId)}
      >
        Mark as completed
      </Button>
    </>
  )
}
