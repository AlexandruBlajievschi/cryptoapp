import { createLazyFileRoute, Link } from '@tanstack/react-router'
import { useQuery } from '@tanstack/react-query'
import { CoinDetailsSkeleton } from './-CoinDetailsSkeleton'
import { IconArrowLeft } from '@tabler/icons-react'
import {
  Alert,
  Anchor,
  Badge,
  Button,
  Group,
  Paper,
  SimpleGrid,
  Stack,
  Text,
  Title,
} from '@mantine/core'
import { MarketFooter } from '../../../components/MarketFooter'
import { CoinTrading } from '../../portfolio/-TradeDialog'
import { WatchlistButton } from '../../watchlist/-WatchlistButton'
import { getMarketCoin } from '../../../api/getMarketCoin'
import { HttpError } from '../../../lib/http'
import {
  formatFullPercentChange,
  formatMarketCapUsd,
  formatPriceUsd,
  formatUtcTimestamp,
} from '../../../lib/marketFormat'

export const Route = createLazyFileRoute('/coins/$id')({
  component: CoinDetail,
})

function CoinDetail() {
  const { id } = Route.useParams()
  const coinId = Number(id)
  const validId =
    /^[1-9]\d*$/.test(id) && Number.isInteger(coinId) && coinId <= 2_147_483_647
  const {
    data: quote,
    dataUpdatedAt,
    isPending,
    isError,
    error,
    isFetching,
    refetch,
  } = useQuery({
    queryKey: ['market', 'coin', coinId],
    queryFn: ({ signal }) => getMarketCoin(coinId, signal),
    enabled: validId,
    gcTime: 0,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  })
  const coin = quote?.data
  const notFound = error instanceof HttpError && error.status === 404

  return (
    <Stack gap="lg" c="dark.8">
      <Anchor
        component={Link}
        to="/dashboard"
        fw={600}
        style={{
          display: 'inline-flex',
          alignItems: 'center',
          gap: 8,
          alignSelf: 'flex-start',
        }}
      >
        <IconArrowLeft size={18} aria-hidden="true" />
        Back to market
      </Anchor>
      {!validId ? (
        <Paper withBorder radius="md" p="xl" role="alert">
          <Title order={1} size="h2">
            Invalid coin ID
          </Title>
          <Text mt="sm">
            Choose a coin from the market dashboard to view its details.
          </Text>
        </Paper>
      ) : notFound ? (
        <Paper withBorder radius="md" p="xl" role="status">
          <Title order={1} size="h2">
            Coin not found
          </Title>
          <Text mt="sm">
            We could not find a coin with this ID. Return to the market to
            choose another coin.
          </Text>
        </Paper>
      ) : (
        <>
          {isError && !isPending && <Title order={1}>Coin details</Title>}
          {isPending && <CoinDetailsSkeleton />}
          {isError && (
            <Alert
              color="red"
              bg="red.0"
              c="dark.8"
              title="Coin data is unavailable"
            >
              <Text size="sm">
                We could not load this coin. The service may be temporarily
                unavailable. Please try again.
              </Text>
              <Button
                mt="md"
                color="blue.9"
                loading={isFetching}
                onClick={() => void refetch()}
              >
                Try again
              </Button>
            </Alert>
          )}
          {coin && !isError && (
            <>
              <Group justify="space-between" align="start">
                <Stack gap="xs" style={{ minWidth: 0 }}>
                  <Title order={1} fz={{ base: 28, sm: 36 }}>
                    {coin.name}
                  </Title>
                  <Badge color="gray" variant="light" radius="sm">
                    {coin.symbol}
                  </Badge>
                </Stack>
                <Group gap="sm" align="start">
                  <CoinTrading
                    key={'trade-' + coin.id}
                    coin={coin}
                    isStale={quote.isStale}
                  />
                  <WatchlistButton key={coin.id} coinId={coin.id} />
                </Group>
              </Group>
              {quote.isStale && (
                <Alert color="yellow" c="dark.8" title="This price is outdated">
                  Live prices are temporarily unavailable. Simulated trading
                  requires a fresh price.
                  <Button
                    display="block"
                    mt="sm"
                    loading={isFetching}
                    onClick={() => void refetch()}
                  >
                    Try again
                  </Button>
                </Alert>
              )}
              {isFetching && (
                <Text role="status" size="sm" c="blue.9">
                  Updating quote. Your current snapshot stays visible.
                </Text>
              )}
              <SimpleGrid cols={{ base: 1, sm: 2, lg: 3 }} spacing="md">
                <Metric
                  label="Price (USD)"
                  value={formatPriceUsd(coin.priceUsd)}
                  definition="The latest reported price of one coin in US dollars."
                />
                <Metric
                  label="24h change"
                  value={formatFullPercentChange(coin.change24hPercent)}
                  definition="The percentage the price has risen or fallen over the past 24 hours. A plus sign means it rose; a minus sign means it fell."
                />
                <Metric
                  label="Market cap (USD)"
                  value={formatMarketCapUsd(coin.marketCapUsd)}
                  definition="The current coin price multiplied by its circulating supply. This is not the amount of money invested in the coin."
                />
                <Metric
                  label="24h volume (USD)"
                  value={formatMarketCapUsd(coin.volume24hUsd)}
                  definition="The reported US-dollar value of this coin traded over the past 24 hours."
                />
                <Metric
                  label="Market rank"
                  value={`#${coin.rank}`}
                  definition="The provider's ranking by market capitalization. A smaller number means a higher rank; it is not a quality or safety rating."
                />
              </SimpleGrid>
              <Paper withBorder radius="md" style={{ overflow: 'hidden' }}>
                <MarketFooter>
                  <Stack gap={4} align="center" maw={900}>
                    <Text size="xs" c="gray.7">
                      Quote updated:{' '}
                      <Timestamp value={Date.parse(coin.lastUpdatedUtc)} />
                    </Text>
                    <Text size="xs" c="gray.7">
                      Retrieved: <Timestamp value={dataUpdatedAt} />
                    </Text>
                    <Text size="xs" c="gray.7">
                      Quote updated is the provider's data time. Retrieved is
                      when this app received the snapshot.
                    </Text>
                  </Stack>
                </MarketFooter>
              </Paper>
            </>
          )}
        </>
      )}
    </Stack>
  )
}

function Metric({
  label,
  value,
  definition,
}: {
  label: string
  value: string
  definition: string
}) {
  return (
    <Paper
      withBorder
      radius="md"
      p="lg"
      component="section"
      style={{ minWidth: 0 }}
    >
      <Title order={2} size="h5" c="dimmed">
        {label}
      </Title>
      <Text fz="xl" fw={700} my="xs" style={{ overflowWrap: 'anywhere' }}>
        {value}
      </Text>
      <Text size="sm" c="dimmed">
        {definition}
      </Text>
    </Paper>
  )
}

function Timestamp({ value }: { value: number }) {
  return Number.isFinite(value) && value > 0 ? (
    <time dateTime={new Date(value).toISOString()}>
      {formatUtcTimestamp(value)}
    </time>
  ) : (
    <>Unavailable</>
  )
}
