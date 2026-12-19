import { Box, Group, Paper, Skeleton, Stack } from '@mantine/core'

export function MarketTableSkeleton({ rows }: { rows: number }) {
  return (
    <Paper
      role="status"
      aria-label="Loading market data"
      withBorder
      radius="md"
      miw={0}
      style={{ overflow: 'hidden' }}
    >
      <Stack gap="md" p="md">
        <Group justify="space-between" mih={38}>
          <Skeleton width={160} height={22} />
          <Skeleton visibleFrom="sm" width={190} height={32} />
        </Group>
        <Stack gap={6}>
          <Skeleton width={90} height={14} />
          <Skeleton height={36} />
        </Stack>
      </Stack>
      <Box miw={720}>
        {Array.from({ length: rows + 1 }, (_, index) => (
          <Group
            key={index}
            wrap="nowrap"
            gap="xl"
            px="md"
            h={index ? 57 : 64}
            bg={index ? undefined : 'gray.0'}
            style={{ borderTop: '1px solid var(--mantine-color-gray-3)' }}
          >
            <Skeleton width="5%" height={12} />
            <Box w="22%">
              <Skeleton width={index % 2 ? '80%' : '60%'} height={14} />
            </Box>
            <Skeleton width="10%" height={14} />
            <Skeleton width="14%" height={14} />
            <Skeleton width="11%" height={18} />
            <Skeleton width="18%" height={14} />
          </Group>
        ))}
      </Box>
    </Paper>
  )
}
