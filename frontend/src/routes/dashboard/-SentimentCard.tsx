import {
  Anchor,
  Box,
  Button,
  Group,
  Paper,
  SimpleGrid,
  Skeleton,
  Stack,
  Text,
  Title,
} from '@mantine/core'
import { useQuery } from '@tanstack/react-query'
import { getMarketSentiment } from '../../api/getMarketSentiment'
import { formatUtcTimestamp } from '../../lib/marketFormat'
import type { MarketSentiment } from '../../types/market'

export function SentimentCard() {
  const { data, isPending, isError, isFetching, refetch } = useQuery({
    queryKey: ['market', 'sentiment'],
    queryFn: ({ signal }) => getMarketSentiment(signal),
    gcTime: 0,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  })

  return (
    <Paper
      component="section"
      aria-labelledby="sentiment-heading"
      withBorder
      radius="md"
      p="md"
    >
      <SimpleGrid cols={{ base: 1, sm: 2 }} spacing={{ base: 'md', sm: 'xl' }}>
        <Stack gap={6}>
          <Title order={2} size="h4" id="sentiment-heading">
            Fear &amp; Greed Index
          </Title>
          <Text size="sm" c="gray.7">
            Low scores suggest investors are cautious. High scores suggest
            they’re eager to take risks. The index measures market mood and
            can’t predict prices.
          </Text>
          {data && !isError && (
            <Text size="xs" c="gray.7">
              Updated{' '}
              <time dateTime={data.timestamp}>
                {formatUtcTimestamp(Date.parse(data.timestamp))}
              </time>
            </Text>
          )}
        </Stack>
        {isPending ? (
          <Stack
            gap="md"
            justify="center"
            role="status"
            aria-label="Loading market sentiment"
          >
            <Skeleton width="55%" height={26} />
            <Skeleton height={10} />
          </Stack>
        ) : isError || !data ? (
          <Stack gap="xs" justify="center" align="start">
            <Text role="status" size="sm" c="gray.8">
              {isError
                ? 'We couldn’t load market sentiment. Please try again.'
                : 'Market sentiment is temporarily unavailable. Alternative.me has no usable reading right now.'}
            </Text>
            <Button
              size="xs"
              variant="light"
              color="blue.9"
              loading={isFetching}
              onClick={() => void refetch()}
            >
              Retry sentiment
            </Button>
          </Stack>
        ) : (
          <SentimentGauge reading={data} />
        )}
      </SimpleGrid>
    </Paper>
  )
}

function SentimentGauge({ reading }: { reading: MarketSentiment }) {
  const { score, classification } = reading
  return (
    <Stack gap="sm" justify="center">
      <Group justify="space-between" gap="xs">
        <Group align="baseline" gap="xs">
          <Text fz={30} fw={700} lh={1}>
            {score}
            <Text component="span" size="sm" c="gray.7">
              {' '}
              / 100
            </Text>
          </Text>
          <Text fw={600}>{classification}</Text>
        </Group>
        <Anchor
          href="https://alternative.me/crypto/fear-and-greed-index/"
          target="_blank"
          rel="noreferrer"
          size="xs"
          c="gray.7"
          underline="always"
        >
          Source: Alternative.me
        </Anchor>
      </Group>
      <Box
        role="meter"
        aria-label="Market sentiment"
        aria-valuemin={0}
        aria-valuemax={100}
        aria-valuenow={score}
        aria-valuetext={`${score} out of 100, ${classification}`}
        pos="relative"
        mx={6}
        h={10}
        style={{
          borderRadius: 8,
          background:
            'linear-gradient(90deg, #d94841, #f08c35, #eac54f, #82bd77, #07856e)',
        }}
      >
        <Box
          pos="absolute"
          top="50%"
          left={`${score}%`}
          w={16}
          h={16}
          bg="white"
          style={{
            transform: 'translate(-50%, -50%)',
            borderRadius: '50%',
            border: '3px solid var(--mantine-color-dark-8)',
          }}
        />
      </Box>
      <Group justify="space-between" c="gray.7">
        <Text size="xs">0 · Fear</Text>
        <Text size="xs">100 · Greed</Text>
      </Group>
    </Stack>
  )
}
