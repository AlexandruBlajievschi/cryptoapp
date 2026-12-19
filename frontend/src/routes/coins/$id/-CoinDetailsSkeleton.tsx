import { Group, Paper, SimpleGrid, Skeleton, Stack } from '@mantine/core'

export function CoinDetailsSkeleton() {
  return (
    <Stack role="status" aria-label="Loading coin details" gap="lg">
      <Group justify="space-between" align="start">
        <Stack gap="xs">
          <Skeleton width={150} height={36} />
          <Skeleton width={50} height={20} />
        </Stack>
        <Skeleton width={130} height={36} />
      </Group>
      <SimpleGrid cols={{ base: 1, sm: 2, lg: 3 }} spacing="md">
        {Array.from({ length: 5 }, (_, index) => (
          <Paper key={index} p="lg" radius="md" withBorder>
            <Stack gap="sm">
              <Skeleton height={14} width="45%" />
              <Skeleton height={26} width="65%" />
              <Skeleton height={12} />
              <Skeleton height={12} width="80%" />
            </Stack>
          </Paper>
        ))}
      </SimpleGrid>
    </Stack>
  )
}
