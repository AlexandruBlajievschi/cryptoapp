import { useState } from 'react'
import { createLazyFileRoute, Link } from '@tanstack/react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import {
  Alert,
  Anchor,
  Button,
  Group,
  Paper,
  Skeleton,
  Stack,
  Text,
  ThemeIcon,
  Title,
} from '@mantine/core'
import { IconRefresh, IconWallet, IconInfoCircle } from '@tabler/icons-react'
import { getHistory, getPortfolio } from '../../api/portfolio'
import { SignInButton } from '../../components/AppHeader'
import { TradeDialog, type TradeDraft } from './-TradeDialog'
import { HoldingsTable, HistoryTable } from './-PortfolioTable'
import { CostBasis, ProfitLossUsd } from './-PortfolioMetrics'
import { ExportTransactions } from './-ExportTransactions'
import { useEntitlements } from '../../lib/useEntitlements'
import { formatPriceUsd, formatUtcTimestamp } from '../../lib/marketFormat'
import { HttpError } from '../../lib/http'
import { sessionKey, useSession } from '../../lib/useSession'

export const Route = createLazyFileRoute('/portfolio')({ component: Portfolio })

function Failure({ name, retry }: { name: string; retry: () => void }) {
  return (
    <Alert color="red" title={'Could not load ' + name}>
      <Button variant="light" onClick={retry}>
        Try again
      </Button>
    </Alert>
  )
}

function Portfolio() {
  const session = useSession()
  return (
    <Stack gap="lg" c="dark.8">
      <Stack gap={6}>
        <Title order={1} fz={{ base: 28, sm: 36 }} lts={-1}>
          My portfolio
        </Title>
        <Group gap={6} wrap="nowrap" c="blue.9">
          <IconInfoCircle aria-hidden size={18} style={{ flexShrink: 0 }} />
          <Text size="sm" fw={500}>
            Virtual portfolio — no real assets or orders
          </Text>
        </Group>
      </Stack>
      {session.isError ? (
        <Failure name="your session" retry={() => void session.refetch()} />
      ) : session.isPending ? (
        <Skeleton height={160} />
      ) : session.data ? (
        <AccountPortfolio key={session.data.id} userId={session.data.id} />
      ) : (
        <Paper withBorder radius="md" p="xl">
          <Stack py="lg" align="center" ta="center">
            <ThemeIcon size={56} radius="xl" variant="light">
              <IconWallet size={28} aria-hidden />
            </ThemeIcon>
            <Title order={2} size="h3">
              Track your virtual investments
            </Title>
            <Text c="dimmed" maw={420}>
              Sign in to see what you own, how prices have changed since you
              bought, and your past trades.
            </Text>
            <div>
              <SignInButton label="Sign in to view portfolio" />
            </div>
          </Stack>
        </Paper>
      )}
    </Stack>
  )
}

function AccountPortfolio({ userId }: { userId: string }) {
  const { entitlements, planCacheKey, isError: planFailed } = useEntitlements()
  const [page, setPage] = useState(1)
  const [draft, setDraft] = useState<TradeDraft | null>(null)
  const client = useQueryClient()
  const options = {
    gcTime: 0,
    retry: false,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
  }
  async function read<T>(signal: AbortSignal, request: () => Promise<T>) {
    try {
      // Skip requests cancelled during a development StrictMode remount.
      await Promise.resolve()
      signal.throwIfAborted()
      return await request()
    } catch (error) {
      if (error instanceof HttpError && error.status === 401)
        void client.invalidateQueries({ queryKey: sessionKey })
      throw error
    }
  }
  const portfolio = useQuery({
    ...options,
    queryKey: ['portfolio', userId, 'holdings', planCacheKey],
    enabled: planCacheKey !== undefined || planFailed,
    queryFn: ({ signal }) => read(signal, () => getPortfolio(signal)),
  })
  const history = useQuery({
    ...options,
    queryKey: ['portfolio', userId, 'history', page],
    queryFn: ({ signal }) => read(signal, () => getHistory(page, signal)),
  })
  const data = portfolio.data
  // The API always supplies a basis (even zero) for a Premium portfolio.
  const showAnalytics =
    entitlements?.isPremium === true && data?.totalCostBasisUsd !== undefined
  const holdings = data?.holdings ?? []
  const oldest = holdings.reduce(
    (time, h) =>
      h.quoteTimestampUtc
        ? Math.min(time, Date.parse(h.quoteTimestampUtc))
        : time,
    Infinity,
  )
  return (
    <>
      {draft && (
        <TradeDialog
          draft={draft}
          userId={userId}
          onClose={() => setDraft(null)}
          onRecorded={() => setPage(1)}
        />
      )}
      {portfolio.isError ? (
        <Failure name="holdings" retry={() => void portfolio.refetch()} />
      ) : !data ? (
        <Skeleton
          height={190}
          radius="md"
          role="status"
          aria-label="Loading holdings"
        />
      ) : (
        <>
          <Paper withBorder radius="md" p="lg" bg="blue.0">
            <Group justify="space-between">
              <Stack gap={4}>
                <Text size="sm" c="blue.9" fw={600}>
                  Total portfolio value · USD
                </Text>
                <Text fz={{ base: 28, sm: 36 }} fw={700} lh={1.2} lts={-1}>
                  {data.totalValueUsd === null
                    ? 'Unavailable'
                    : formatPriceUsd(data.totalValueUsd)}
                </Text>
                {Number.isFinite(oldest) && (
                  <Text size="xs" c="gray.7">
                    Oldest quote · {formatUtcTimestamp(oldest)}
                  </Text>
                )}
              </Stack>
              <Button
                color="blue.9"
                variant="white"
                radius="md"
                loading={portfolio.isFetching || history.isFetching}
                leftSection={<IconRefresh size={16} aria-hidden />}
                onClick={() => {
                  void portfolio.refetch()
                  void history.refetch()
                }}
              >
                Refresh
              </Button>
            </Group>
            {showAnalytics && (
              <Stack mt="md" gap="xs">
                <Group gap="xl">
                  <div>
                    <Text size="sm" c="blue.9">
                      Cost basis
                    </Text>
                    <Text fw={700}>
                      <CostBasis value={data.totalCostBasisUsd} />
                    </Text>
                  </div>
                  <div>
                    <Text size="sm" c="blue.9">
                      Unrealised P&amp;L (USD)
                    </Text>
                    <ProfitLossUsd value={data.totalUnrealizedPnlUsd} />
                  </div>
                </Group>
                <Text size="xs" c="gray.7">
                  Cost basis is what you paid for the units you still hold,
                  using your average buy price.
                </Text>
              </Stack>
            )}
          </Paper>
          {!data.isValuationComplete && (
            <Alert color="orange" title="Some prices are unavailable">
              The total will return when all quotes are available. Your
              quantities and average buy prices are still shown.
            </Alert>
          )}
          <Paper withBorder radius="md">
            <Group justify="space-between" p="md">
              <Title order={2} size="h3">
                Holdings
              </Title>
              <Anchor component={Link} to="/dashboard" size="sm" fw={600}>
                Browse market
              </Anchor>
            </Group>
            {holdings.length ? (
              <>
                <HoldingsTable
                  holdings={holdings}
                  showAnalytics={showAnalytics}
                  onTrade={setDraft}
                />
                <Stack p="md" gap={4}>
                  <Text size="sm" c="gray.7">
                    Unrealised P&amp;L compares the current price with your
                    average buy price for coins you still hold.
                  </Text>
                  <Text size="xs" c="gray.7">
                    USD quotes from{' '}
                    <Anchor
                      href="https://coinmarketcap.com/"
                      target="_blank"
                      rel="noreferrer"
                      inherit
                      underline="always"
                    >
                      CoinMarketCap
                    </Anchor>
                  </Text>
                </Stack>
              </>
            ) : (
              <Text px="md" pb="lg" c="dimmed" size="sm">
                No open holdings. Browse the market, open a coin and select Buy
                to record a virtual purchase.
              </Text>
            )}
          </Paper>
        </>
      )}
      <Paper withBorder radius="md">
        <Group p="md" justify="space-between">
          <Title order={2} size="h3">
            Transaction history
          </Title>
          <ExportTransactions userId={userId} />
        </Group>
        {history.isError ? (
          <Failure
            name="transaction history"
            retry={() => void history.refetch()}
          />
        ) : !history.data ? (
          <Skeleton
            height={110}
            role="status"
            aria-label="Loading transaction history"
          />
        ) : (
          <>
            {history.data.items.length ? (
              <HistoryTable trades={history.data.items} holdings={holdings} />
            ) : (
              <Text px="md" pb="lg" c="dimmed" size="sm">
                {page === 1 ? 'No transactions yet.' : 'No more transactions.'}
              </Text>
            )}
            {(page > 1 || history.data.hasNext) && (
              <Group p="md" justify="space-between" gap={6}>
                <Button
                  variant="default"
                  size="xs"
                  disabled={page === 1}
                  onClick={() => setPage(page - 1)}
                >
                  Previous
                </Button>
                <Text size="sm" aria-live="polite">
                  Page {page}
                </Text>
                <Button
                  variant="default"
                  size="xs"
                  disabled={!history.data.hasNext}
                  onClick={() => setPage(page + 1)}
                >
                  Next
                </Button>
              </Group>
            )}
          </>
        )}
      </Paper>
    </>
  )
}
