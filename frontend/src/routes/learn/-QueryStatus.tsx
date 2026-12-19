import { Alert, Button, Stack } from '@mantine/core'
import type { UseQueryResult } from '@tanstack/react-query'
import { LearningSkeleton, type LearningSection } from './-LearningSkeleton'

export function QueryStatus({
  query,
  label,
}: {
  query: UseQueryResult
  label: LearningSection
}) {
  if (query.isPending)
    return (
      <Stack role="status" aria-label={'Loading ' + label} gap="sm">
        <LearningSkeleton section={label} />
      </Stack>
    )
  if (query.isError)
    return (
      <Alert color="red" title={`Could not load ${label}`}>
        <Button
          mt="xs"
          variant="light"
          color="red"
          loading={query.isFetching}
          onClick={() => void query.refetch()}
        >
          Try again
        </Button>
      </Alert>
    )
  return null
}
