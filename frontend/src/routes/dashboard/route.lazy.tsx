import { useState } from 'react'
import { createLazyFileRoute } from '@tanstack/react-router'
import { useQuery } from '@tanstack/react-query'
import {
  Alert,
  Badge,
  Button,
  Divider,
  Flex,
  Group,
  Loader,
  TextInput,
  Paper,
  Stack,
  Text,
  Title,
} from '@mantine/core'
import { getMarketCoins } from '../../api/getMarketCoins'
import { MarketTable } from './-MarketTable'
import { MarketFooter } from '../../components/MarketFooter'
import { cycleMarketSort, selectMarketCoins } from './-marketView'
import type { MarketSort } from './-marketView'
import {
  formatUtcTimestamp,
  oldestQuoteTimestamp,
} from '../../lib/marketFormat'

export const Route = createLazyFileRoute('/dashboard')({ component: Dashboard })

function Dashboard() {
  const [search, setSearch] = useState('')
  const [sort, setSort] = useState<MarketSort>(null)
  const {
    data: coins,
    dataUpdatedAt,
    isPending,
    isError,
    isFetching,
    refetch,
  } = useQuery({
    queryKey: ['market', 'coins'],
    queryFn: ({ signal }) => getMarketCoins(signal),
    staleTime: 60_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  })
  const oldestQuote = coins ? oldestQuoteTimestamp(coins) : null
  const visibleCoins = selectMarketCoins(coins ?? [], search, sort)

  return (
    <Stack gap="lg" c="dark.8">
      <Flex
        component="header"
        direction={{ base: 'column', sm: 'row' }}
        align={{ base: 'stretch', sm: 'center' }}
        justify="space-between"
        gap="lg"
      >
        <Stack gap="xs">
          <Text size="xs" c="teal.8" fw={700} tt="uppercase" lts={1}>
            Explore the market
          </Text>
          <Title order={1} fz={{ base: 28, sm: 36 }} lts={-1}>
            Crypto market overview
          </Title>
          <Text c="dimmed">
            Get to know the top 50 cryptocurrencies, one metric at a time.
          </Text>
        </Stack>
        <Button
          color="blue.9"
          size="md"
          radius="md"
          loading={isFetching}
          w={{ base: '100%', sm: 'auto' }}
          onClick={() => void refetch()}
        >
          Refresh prices
        </Button>
      </Flex>
      {isPending && (
        <Paper withBorder radius="md" p="xl" role="status">
          <Group gap="sm" mb="xs">
            <Loader size="sm" aria-hidden="true" />
            <Title order={2} size="h4">
              Loading market data
            </Title>
          </Group>
          <Text c="dimmed">
            Fetching the latest available quotes. This can take a moment.
          </Text>
        </Paper>
      )}
      {isError && (
        <Alert
          color="red"
          variant="light"
          bg="red.0"
          c="dark.8"
          radius="md"
          p="lg"
          title={
            <Title order={2} size="h4">
              {coins ? 'Could not update prices' : 'Market data is unavailable'}
            </Title>
          }
        >
          <Text size="sm" c="dark.7">
            {coins
              ? 'Previously loaded quotes are still shown below. Check their timestamps before using them.'
              : 'We could not load market prices. The service may be temporarily unavailable. Please try again.'}
          </Text>
          <Button
            mt="md"
            color="blue.9"
            variant="filled"
            loading={isFetching}
            onClick={() => void refetch()}
          >
            Try again
          </Button>
        </Alert>
      )}
      {coins && (
        <Paper
          component="section"
          withBorder
          radius="md"
          miw={0}
          style={{ overflow: 'hidden' }}
          aria-labelledby="market-coins-heading"
        >
          <Group justify="space-between" p="md" gap="md">
            <Group gap="sm">
              <Title order={2} size="h4" id="market-coins-heading">
                Market snapshot
              </Title>
              <Badge color="gray" variant="light" tt="none">
                {coins.length} coins
              </Badge>
            </Group>
            <Stack gap={2}>
              <Text size="xs" c="dimmed">
                Oldest quote:{' '}
                {oldestQuote ? (
                  <time dateTime={new Date(oldestQuote).toISOString()}>
                    {formatUtcTimestamp(oldestQuote)}
                  </time>
                ) : (
                  'Unavailable'
                )}
              </Text>
              <Text size="xs" c="dimmed">
                Retrieved:{' '}
                <time dateTime={new Date(dataUpdatedAt).toISOString()}>
                  {formatUtcTimestamp(dataUpdatedAt)}
                </time>
              </Text>
            </Stack>
          </Group>
          {coins.length > 0 && (
            <TextInput
              label="Search coins"
              placeholder="Name or symbol"
              value={search}
              onChange={(event) => setSearch(event.currentTarget.value)}
              mx="md"
              mb="md"
            />
          )}
          <Divider />
          {isFetching && (
            <Text p="sm" bg="blue.0" c="blue.9" size="sm" role="status">
              Updating quotes. Your current snapshot stays visible.
            </Text>
          )}
          {coins.length === 0 ? (
            <Stack gap="xs" p="xl" role="status">
              <Title order={3} size="h4">
                No coins to show yet
              </Title>
              <Text c="dimmed">
                The market service returned an empty list. Use Refresh prices to
                check again.
              </Text>
            </Stack>
          ) : (
            <MarketTable
              coins={visibleCoins}
              sort={sort}
              onSort={(field) =>
                setSort((current) => cycleMarketSort(current, field))
              }
            />
          )}
          {coins.length > 0 && visibleCoins.length === 0 && (
            <Stack gap="xs" p="xl" role="status">
              <Title order={3} size="h4">
                No coins match your search
              </Title>
              <Text c="dimmed">
                Try another coin name or symbol, or clear the search to show all
                loaded coins.
              </Text>
            </Stack>
          )}
          <Divider />
          <MarketFooter />
        </Paper>
      )}
    </Stack>
  )
}
