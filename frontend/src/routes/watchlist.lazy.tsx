import { createLazyFileRoute, Link } from '@tanstack/react-router'
import { useQueries, useQuery } from '@tanstack/react-query'
import {
  Alert,
  Anchor,
  Badge,
  Button,
  Divider,
  Grid,
  Group,
  Paper,
  Progress,
  Skeleton,
  Stack,
  Text,
  ThemeIcon,
  Title,
} from '@mantine/core'
import {
  IconArrowRight,
  IconRefresh,
  IconStar,
  IconTrash,
} from '@tabler/icons-react'
import { getMarketCoin } from '../api/getMarketCoin'
import { getMarketCoins } from '../api/getMarketCoins'
import { SignInButton } from '../components/AppHeader'
import { MarketFooter } from '../components/MarketFooter'
import {
  formatPercentChange,
  formatPriceUsd,
  formatUtcTimestamp,
} from '../lib/marketFormat'
import { useWatchlist } from '../lib/useWatchlist'

export const Route = createLazyFileRoute('/watchlist')({
  component: Watchlist,
})

function Watchlist() {
  const { session, watchlist, list, full, message, pending, change } =
    useWatchlist()
  const failed = session.isError
    ? session
    : watchlist.isError
      ? watchlist
      : null
  const guest = session.isSuccess && !session.data

  return (
    <Stack gap="lg" c="dark.8">
      <Group justify="space-between">
        <Stack gap={4}>
          <Text size="xs" c="teal.8" fw={700} tt="uppercase" lts={1}>
            Saved coins
          </Text>
          <Title order={1} fz={{ base: 28, sm: 36 }} lts={-1}>
            {list?.name ?? 'My Watchlist'}
          </Title>
        </Stack>
        {list && (
          <Stack gap={6} miw={150}>
            <Text size="sm" fw={600} aria-live="polite">
              {list.coinIds.length} of {list.coinLimit} coins saved
            </Text>
            <Progress
              aria-label="Watchlist capacity"
              color={full ? 'orange.8' : 'teal.8'}
              value={(100 * list.coinIds.length) / list.coinLimit}
            />
          </Stack>
        )}
      </Group>
      {failed ? (
        <Alert
          color="red"
          title={
            session.isError
              ? 'Could not check your session'
              : 'Could not load your watchlist'
          }
        >
          <Button
            mt="sm"
            variant="light"
            onClick={() => void failed.refetch()}
            loading={failed.isFetching}
          >
            Try again
          </Button>
        </Alert>
      ) : guest || list?.coinIds.length === 0 ? (
        <Paper withBorder radius="md" p="xl">
          <Stack align="center" ta="center" gap="sm" py="lg">
            <ThemeIcon size={56} radius="xl" variant="light" color="blue">
              <IconStar size={28} aria-hidden />
            </ThemeIcon>
            <Title order={2} size="h3">
              {guest
                ? 'Keep track of your favorite coins'
                : 'Your watchlist is empty'}
            </Title>
            <Text c="dimmed" maw={440}>
              {guest
                ? 'Sign in to save coins and see their latest prices across devices.'
                : 'Open a coin from the dashboard and select Add to watchlist to follow its price here.'}
            </Text>
            {guest && (
              <div>
                <SignInButton label="Sign in to view watchlist" />
              </div>
            )}
            <BrowseMarket />
          </Stack>
        </Paper>
      ) : !list ? (
        <Stack role="status" aria-label="Loading watchlist">
          {[1, 2, 3].map((i) => (
            <Skeleton key={i} height={80} radius="md" />
          ))}
        </Stack>
      ) : (
        <>
          {full && (
            <Alert color="orange" title="Watchlist full">
              Remove a coin to make room for another.
            </Alert>
          )}
          {message && <Alert color="red">{message}</Alert>}
          <SavedQuotes
            ids={list.coinIds}
            removing={pending ? change.variables?.coinId : undefined}
            remove={(coinId) =>
              change.mutate({ listId: list.id, coinId, remove: true })
            }
          />
        </>
      )}
    </Stack>
  )
}

function BrowseMarket() {
  return (
    <Anchor component={Link} to="/dashboard" fw={600}>
      <Group component="span" gap={6}>
        Browse market <IconArrowRight size={16} aria-hidden />
      </Group>
    </Anchor>
  )
}

function SavedQuotes({
  ids,
  remove,
  removing,
}: {
  ids: number[]
  remove: (coinId: number) => void
  removing?: number
}) {
  // Share the dashboard snapshot for several coins. A single coin uses its detail cache.
  const multiple = ids.length > 1
  const snapshot = useQuery({
    queryKey: ['market', 'coins'],
    queryFn: ({ signal }) => getMarketCoins(signal),
    enabled: multiple,
    staleTime: 60_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  })
  const listed = new Map(snapshot.data?.map((coin) => [coin.id, coin]))
  // A failed listing should not trigger a burst of up to ten detail requests.
  const fallbackIds = multiple
    ? snapshot.isSuccess
      ? ids.filter((id) => !listed.has(id))
      : []
    : ids
  const details = useQueries({
    queries: fallbackIds.map((id) => ({
      queryKey: ['market', 'coin', id],
      queryFn: ({ signal }: { signal: AbortSignal }) =>
        getMarketCoin(id, signal),
      initialData: listed.get(id),
      initialDataUpdatedAt: snapshot.dataUpdatedAt,
      staleTime: 60_000,
      refetchOnWindowFocus: false,
      refetchOnReconnect: false,
      retry: false,
    })),
  })
  const refreshing =
    (multiple && snapshot.isFetching) || details.some((q) => q.isFetching)
  function refresh() {
    if (multiple) void snapshot.refetch()
    for (const quote of details) void quote.refetch()
  }

  return (
    <Paper withBorder radius="md">
      <Group p="md" justify="space-between">
        <BrowseMarket />
        <Button
          color="blue.9"
          loading={refreshing}
          leftSection={<IconRefresh size={16} aria-hidden />}
          onClick={refresh}
        >
          Refresh prices
        </Button>
      </Group>
      {multiple && snapshot.isError && (
        <Alert color="red" radius={0} title="Could not refresh prices">
          Use Refresh prices to retry. Any prices shown are from an earlier
          snapshot.
        </Alert>
      )}
      <Stack gap={0} role="list">
        {ids.map((id) => {
          const detail = details[fallbackIds.indexOf(id)]
          const coin = detail?.data ?? listed.get(id)
          const loading = detail?.isPending ?? (multiple && snapshot.isPending)
          const name = coin?.name ?? 'Coin #' + id
          return (
            <Stack key={id} role="listitem" gap={0}>
              <Divider />
              <Grid align="center" p="md" gap="sm">
                <Grid.Col span="auto" miw={0}>
                  <Stack gap={3}>
                    <Anchor
                      renderRoot={(props) => (
                        <Link
                          {...props}
                          to="/coins/$id"
                          params={{ id: String(id) }}
                        />
                      )}
                      fw={700}
                      c="blue.9"
                      truncate
                    >
                      {name}
                    </Anchor>
                    {coin && (
                      <Text size="xs" c="dimmed">
                        {coin.symbol} · Rank #{coin.rank}
                      </Text>
                    )}
                  </Stack>
                </Grid.Col>
                <Grid.Col span={{ base: 12, sm: 6 }} order={{ base: 1, sm: 0 }}>
                  {coin ? (
                    <Group justify="space-between" gap="xs">
                      <Stack gap={3}>
                        <Text fw={600}>{formatPriceUsd(coin.priceUsd)}</Text>
                        <Text size="xs" c="dimmed">
                          {detail?.isError && 'Previous quote · '}
                          {formatUtcTimestamp(Date.parse(coin.lastUpdatedUtc))}
                        </Text>
                      </Stack>
                      <Badge
                        tt="none"
                        size="lg"
                        variant="light"
                        c="dark.8"
                        color={
                          coin.change24hPercent < 0
                            ? 'red'
                            : coin.change24hPercent > 0
                              ? 'green'
                              : 'gray'
                        }
                      >
                        {formatPercentChange(coin.change24hPercent)} · 24h
                      </Badge>
                    </Group>
                  ) : loading ? (
                    <Skeleton
                      height={36}
                      role="status"
                      aria-label={'Loading quote for ' + name}
                    />
                  ) : (
                    <Text size="sm" c="dimmed">
                      Quote unavailable
                    </Text>
                  )}
                </Grid.Col>
                <Grid.Col span="content">
                  <Button
                    color="red.8"
                    variant="subtle"
                    size="compact-sm"
                    mih={40}
                    aria-label={'Remove ' + name + ' from watchlist'}
                    leftSection={<IconTrash size={16} aria-hidden />}
                    loading={removing === id}
                    disabled={removing !== undefined}
                    onClick={() => remove(id)}
                  >
                    Remove
                  </Button>
                </Grid.Col>
              </Grid>
            </Stack>
          )
        })}
      </Stack>
      {details.some((q) => q.isError) && (
        <Alert color="orange" radius={0}>
          Some prices could not be updated. Use Refresh prices to retry.
        </Alert>
      )}
      <Divider />
      <MarketFooter />
    </Paper>
  )
}
