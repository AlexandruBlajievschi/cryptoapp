import { Link, useNavigate } from '@tanstack/react-router'
import {
  Anchor,
  Badge,
  Table,
  Tooltip,
  UnstyledButton,
  VisuallyHidden,
} from '@mantine/core'
import { IconArrowDown, IconArrowUp, IconArrowsSort } from '@tabler/icons-react'
import { marketColumns } from './-marketView'
import type { MarketSort, MarketSortField } from './-marketView'
import type { MarketCoin } from '../../types/market'
import {
  formatFullPercentChange,
  formatMarketCapUsd,
  formatPercentChange,
  formatPriceUsd,
} from '../../lib/marketFormat'

export function MarketTable({
  coins,
  sort,
  onSort,
}: {
  coins: MarketCoin[]
  sort: MarketSort
  onSort: (field: MarketSortField) => void
}) {
  const navigate = useNavigate()

  return (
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
            {marketColumns.map(({ field, label, numeric }) => {
              const active = sort?.field === field
              const Icon = active
                ? sort.direction === 'asc'
                  ? IconArrowUp
                  : IconArrowDown
                : IconArrowsSort
              const nextAction = !active
                ? 'sort ascending'
                : sort.direction === 'asc'
                  ? 'sort descending'
                  : 'restore default rank order'
              return (
                <Table.Th
                  key={field}
                  scope="col"
                  ta={numeric ? 'right' : 'left'}
                  aria-sort={
                    active
                      ? sort.direction === 'asc'
                        ? 'ascending'
                        : 'descending'
                      : sort === null && field === 'rank'
                        ? 'ascending'
                        : 'none'
                  }
                >
                  <UnstyledButton
                    type="button"
                    onClick={() => onSort(field)}
                    aria-label={`${label}: ${nextAction}`}
                    c={active ? 'blue.9' : 'gray.7'}
                    fw={600}
                    fz="sm"
                    w="100%"
                    style={{
                      display: 'flex',
                      alignItems: 'center',
                      justifyContent: numeric ? 'flex-end' : 'flex-start',
                      gap: 6,
                      minHeight: 28,
                    }}
                  >
                    {label}
                    <Icon
                      size={14}
                      aria-hidden="true"
                      style={{ flexShrink: 0 }}
                    />
                  </UnstyledButton>
                </Table.Th>
              )
            })}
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
  )
}
