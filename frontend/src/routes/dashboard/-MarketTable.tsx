import { Link, useNavigate } from '@tanstack/react-router'
import {
  Anchor,
  Badge,
  Divider,
  Table,
  Tooltip,
  VisuallyHidden,
} from '@mantine/core'
import { MarketFooter } from '../../components/MarketFooter'
import type { MarketCoin } from '../../types/market'
import {
  formatFullPercentChange,
  formatMarketCapUsd,
  formatPercentChange,
  formatPriceUsd,
} from '../../lib/marketFormat'

export function MarketTable({ coins }: { coins: MarketCoin[] }) {
  const navigate = useNavigate()

  return (
    <>
      <Table.ScrollContainer
        minWidth={720}
        type="native"
        role="region"
        aria-label="Market coins table"
        tabIndex={0}
      >
        <Table
          highlightOnHover
          horizontalSpacing="md"
          verticalSpacing="md"
          tabularNums
          styles={{
            th: { whiteSpace: 'nowrap' },
            td: { whiteSpace: 'nowrap' },
          }}
        >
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
              <Table.Tr
                key={coin.id}
                style={{ cursor: 'pointer' }}
                onClick={(event) => {
                  const interactive =
                    event.target instanceof Element
                      ? event.target.closest('a, button, [tabindex]')
                      : null
                  if (interactive && event.currentTarget.contains(interactive))
                    return
                  if (
                    event.button !== 0 ||
                    event.ctrlKey ||
                    event.metaKey ||
                    event.shiftKey ||
                    event.altKey ||
                    window.getSelection()?.toString()
                  )
                    return
                  void navigate({
                    to: '/coins/$id',
                    params: { id: String(coin.id) },
                  })
                }}
              >
                <Table.Td c="dimmed">{coin.rank}</Table.Td>
                <Table.Th scope="row" fw={600}>
                  <Anchor
                    renderRoot={(props) => (
                      <Link
                        {...props}
                        to="/coins/$id"
                        params={{ id: String(coin.id) }}
                      />
                    )}
                    fw={600}
                  >
                    {coin.name}
                  </Anchor>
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
      <MarketFooter />
    </>
  )
}
