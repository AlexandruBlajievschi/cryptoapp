import {
  Badge,
  Divider,
  Table,
  Text,
  Tooltip,
  VisuallyHidden,
} from '@mantine/core'
import type { MarketCoin } from './-market'
import {
  formatFullPercentChange,
  formatMarketCapUsd,
  formatPercentChange,
  formatPriceUsd,
} from './-marketFormat'

export function MarketTable({ coins }: { coins: MarketCoin[] }) {
  return (
    <>
      <Text size="xs" c="dimmed" p="sm" bg="gray.0" id="market-table-help">
        On smaller screens, scroll the table sideways to see every metric.
      </Text>
      <Table.ScrollContainer
        minWidth={720}
        type="native"
        role="region"
        aria-label="Market coins table"
        aria-describedby="market-table-help"
        tabIndex={0}
      >
        <Table
          highlightOnHover
          horizontalSpacing="md"
          verticalSpacing="md"
          tabularNums
          captionSide="top"
          styles={{
            th: { whiteSpace: 'nowrap' },
            td: { whiteSpace: 'nowrap' },
          }}
        >
          <Table.Caption c="dimmed" ta="left" px="md" py="xs">
            Top {coins.length} cryptocurrencies by market rank. All monetary
            values are in US dollars.
          </Table.Caption>
          <Table.Thead bg="gray.0" c="dimmed">
            <Table.Tr>
              <Table.Th scope="col">Rank</Table.Th>
              <Table.Th scope="col">Name</Table.Th>
              <Table.Th scope="col">Symbol</Table.Th>
              <Table.Th scope="col" ta="right">
                Price (USD)
              </Table.Th>
              <Table.Th scope="col" ta="right">
                24h change
              </Table.Th>
              <Table.Th scope="col" ta="right">
                Market cap (USD)
              </Table.Th>
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {coins.map((coin) => (
              <Table.Tr key={coin.id}>
                <Table.Td c="dimmed">{coin.rank}</Table.Td>
                <Table.Th scope="row" fw={600}>
                  {coin.name}
                </Table.Th>
                <Table.Td>
                  <Badge color="gray" variant="light" radius="sm">
                    {coin.symbol}
                  </Badge>
                </Table.Td>
                <Table.Td ta="right">{formatPriceUsd(coin.priceUsd)}</Table.Td>
                <Table.Td ta="right">
                  <Tooltip
                    label={`${formatFullPercentChange(coin.change24hPercent)} over 24 hours`}
                    withArrow
                    events={{ hover: true, focus: true, touch: true }}
                  >
                    <Badge
                      pos="relative"
                      w={104}
                      h={24}
                      size="lg"
                      variant="light"
                      radius="sm"
                      tt="none"
                      c="dark.8"
                      tabIndex={0}
                      color={
                        !Number.isFinite(coin.change24hPercent) ||
                        coin.change24hPercent === 0
                          ? 'gray'
                          : coin.change24hPercent > 0
                            ? 'green'
                            : 'red'
                      }
                    >
                      <span aria-hidden="true">
                        {formatPercentChange(coin.change24hPercent)}
                      </span>
                      <VisuallyHidden>
                        {formatFullPercentChange(coin.change24hPercent)} change
                        over 24 hours
                      </VisuallyHidden>
                    </Badge>
                  </Tooltip>
                </Table.Td>
                <Table.Td ta="right">
                  {formatMarketCapUsd(coin.marketCapUsd)}
                </Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      </Table.ScrollContainer>
      <Divider />
      <Text size="xs" c="dimmed" p="md">
        <Text component="span" fw={600}>
          24h change
        </Text>{' '}
        is the price movement over the last day.{' '}
        <Text component="span" fw={600}>
          Market cap
        </Text>{' '}
        is the coin price multiplied by its circulating supply.
      </Text>
    </>
  )
}
