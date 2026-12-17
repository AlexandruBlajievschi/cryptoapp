import { Alert, Button, Skeleton, Stack, Text } from '@mantine/core'
import type { UseQueryResult } from '@tanstack/react-query'

export function QueryStatus({
  query,
  label,
}: {
  query: UseQueryResult
  label: string
}) {
  if (query.isPending)
    return (
      <Stack role="status" gap="sm">
        <Text>Loading {label}…</Text>
        <Skeleton height={64} />
        <Skeleton height={64} />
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
