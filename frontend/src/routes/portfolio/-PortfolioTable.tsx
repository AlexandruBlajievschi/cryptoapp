import type { ReactNode } from 'react'
import { Anchor, Badge, Group, Text } from '@mantine/core'
import { Link } from '@tanstack/react-router'
import type { Holding, Trade } from '../../api/portfolio'
import {
  formatPriceUsd,
  formatFullPercentChange,
  formatUtcTimestamp,
} from '../../lib/marketFormat'
import { TradeButtons, type TradeDraft } from './-TradeDialog'
import classes from './-PortfolioTable.module.css'
import { CostBasis, ProfitLossUsd } from './-PortfolioMetrics'

const quantity = new Intl.NumberFormat('en-US', { maximumFractionDigits: 16 })
const usd = (value: number | null) =>
  value === null ? 'Unavailable' : formatPriceUsd(value)

function Coin({
  id,
  holding,
  trade,
}: {
  id: number
  holding?: Holding
  trade?: Trade
}) {
  const name = trade?.coinName ?? holding?.name
  const symbol = trade?.coinSymbol ?? holding?.symbol
  return (
    <Group gap={6}>
      <Anchor
        renderRoot={(props) => (
          <Link {...props} to="/coins/$id" params={{ id: String(id) }} />
        )}
        fw={600}
        size="sm"
      >
        {name ?? 'CMC #' + id}
      </Anchor>
      {symbol && (
        <Text component="span" size="xs" c="gray.7">
          {symbol}
        </Text>
      )}
    </Group>
  )
}

function ReturnPercent({ value }: { value: number | null }) {
  if (value === null) return <>Unavailable</>
  const label =
    value !== 0 && Math.abs(value) < 0.005
      ? value > 0
        ? '+<0.01%'
        : '−<0.01%'
      : formatFullPercentChange(value)
  return (
    <Text
      span
      fw={700}
      size="sm"
      c={value > 0 ? 'teal.9' : value < 0 ? 'red.9' : 'gray.7'}
    >
      {label}
    </Text>
  )
}

function PortfolioTable({
  title,
  columns,
  rows,
}: {
  title: string
  columns: string[]
  rows: { id: number; cells: ReactNode[] }[]
}) {
  return (
    <table className={classes.table} aria-label={title}>
      <thead>
        <tr>
          {columns.map((label) => (
            <th key={label} scope="col">
              {label}
            </th>
          ))}
        </tr>
      </thead>
      <tbody>
        {rows.map((row) => (
          <tr key={row.id}>
            {row.cells.map((cell, index) => (
              <td key={columns[index]}>
                <span className={classes.label} aria-hidden>
                  {columns[index]}
                </span>
                {cell}
              </td>
            ))}
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function allocationLabel(percent?: number) {
  if (percent === undefined) return 'Unavailable'
  if (percent > 0 && percent < 0.005) return '<0.01%'
  return percent.toFixed(2) + '%'
}

export function HoldingsTable({
  holdings,
  showAnalytics,
  onTrade,
}: {
  holdings: Holding[]
  showAnalytics: boolean
  onTrade: (draft: TradeDraft) => void
}) {
  return (
    <PortfolioTable
      title="Holdings"
      columns={[
        'Coin',
        'Quantity',
        'Current price',
        'Avg. buy price',
        'Value',
        'Unrealised P&L',
        'Trade',
      ]}
      rows={holdings.map((h) => {
        const { name, symbol, currentPriceUsd } = h
        return {
          id: h.cmcCoinId,
          cells: [
            <Coin key="coin" id={h.cmcCoinId} holding={h} />,
            quantity.format(h.quantity),
            usd(h.currentPriceUsd),
            <div key="average">
              {usd(h.averageBuyPriceUsd)}
              {showAnalytics && (
                <Text size="xs" c="gray.7" mt={4}>
                  Basis <CostBasis value={h.costBasisUsd} />
                </Text>
              )}
            </div>,
            <div key="value">
              <strong>{usd(h.currentValueUsd)}</strong>
              {showAnalytics && (
                <Text size="xs" c="gray.7" mt={4}>
                  Allocation {allocationLabel(h.allocationPercent)}
                </Text>
              )}
            </div>,
            <div key="pnl">
              <ReturnPercent value={h.unrealizedPnlPercent} />
              {showAnalytics && (
                <Text size="xs" mt={4}>
                  USD <ProfitLossUsd value={h.unrealizedPnlUsd} />
                </Text>
              )}
            </div>,
            currentPriceUsd !== null &&
            currentPriceUsd > 0 &&
            name &&
            symbol ? (
              <TradeButtons
                key="trade"
                compact
                name={name}
                onSelect={(side) =>
                  onTrade({
                    id: h.cmcCoinId,
                    name,
                    symbol,
                    price: currentPriceUsd,
                    time: h.quoteTimestampUtc,
                    side,
                    owned: h.quantity,
                  })
                }
              />
            ) : (
              <Text key="trade" size="xs" c="dimmed">
                Quote required
              </Text>
            ),
          ],
        }
      })}
    />
  )
}

export function HistoryTable({
  trades,
  holdings,
}: {
  trades: Trade[]
  holdings: Holding[]
}) {
  return (
    <PortfolioTable
      title="Transaction history"
      columns={['Date', 'Trade', 'Coin', 'Quantity', 'Unit price', 'Total']}
      rows={trades.map((t) => ({
        id: t.id,
        cells: [
          formatUtcTimestamp(Date.parse(t.occurredAtUtc)),
          <Badge
            key="side"
            variant="light"
            radius="sm"
            color={t.side === 'BUY' ? 'teal' : 'orange'}
            c={t.side === 'BUY' ? 'teal.9' : 'orange.9'}
          >
            {t.side}
          </Badge>,
          <Coin
            key="coin"
            id={t.cmcCoinId}
            trade={t}
            holding={holdings.find((h) => h.cmcCoinId === t.cmcCoinId)}
          />,
          quantity.format(t.quantity),
          usd(t.unitPriceUsd),
          usd(t.totalUsd),
        ],
      }))}
    />
  )
}
