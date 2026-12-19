import { Group, Paper, SimpleGrid, Skeleton, Stack } from '@mantine/core'

export type LearningSection =
  'lessons' | 'lesson' | 'lesson list' | 'glossary' | 'quiz'

export function LearningSkeleton({ section }: { section: LearningSection }) {
  switch (section) {
    case 'lessons':
      return (
        <SimpleGrid cols={{ base: 1, sm: 2 }} spacing="md">
          {Array.from({ length: 6 }, (_, index) => (
            <Paper
              key={index}
              withBorder
              radius="md"
              p={{ base: 'md', sm: 'lg' }}
            >
              <Group wrap="nowrap">
                <Skeleton height={44} width={44} />
                <Stack gap="xs" flex={1}>
                  <Skeleton height={12} width={70} />
                  <Skeleton height={18} width={index % 2 ? '68%' : '88%'} />
                </Stack>
              </Group>
            </Paper>
          ))}
        </SimpleGrid>
      )
    case 'lesson list':
      return <Skeleton height={32} />
    case 'lesson':
      return (
        <>
          <Skeleton height={32} />
          <Skeleton height={40} width="72%" my="md" />
          {[100, 95, 98, 60, 92, 100, 75].map((width, index) => (
            <Skeleton
              key={index}
              height={16}
              width={width + '%'}
              mt={index === 4 ? 'lg' : 0}
            />
          ))}
        </>
      )
    case 'glossary':
      return (
        <>
          <Skeleton height={14} width={110} />
          <Skeleton height={36} />
          <Skeleton height={14} width={100} my="xs" />
          {Array.from({ length: 6 }, (_, index) => (
            <Skeleton key={index} height={50} radius="md" />
          ))}
        </>
      )
    case 'quiz':
      return (
        <Paper p="lg" radius="md" withBorder>
          <Stack>
            <Skeleton height={28} width="45%" />
            <Skeleton height={16} width="78%" />
            <Skeleton height={36} width={120} />
          </Stack>
        </Paper>
      )
  }
}
