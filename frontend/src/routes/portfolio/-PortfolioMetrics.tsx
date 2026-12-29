import { Text } from '@mantine/core'
import { formatPriceUsd } from '../../lib/marketFormat'

export function CostBasis({ value }: { value?: number }) {
  return <>{value === undefined ? 'Unavailable' : formatPriceUsd(value)}</>
}

export function ProfitLossUsd({ value }: { value?: number }) {
  if (value === undefined) return <>Unavailable</>
  const sign = value > 0 ? '+' : value < 0 ? '−' : ''
  return (
    <Text
      span
      inherit
      fw={700}
      c={value > 0 ? 'teal.9' : value < 0 ? 'red.9' : 'gray.7'}
    >
      {sign}
      {formatPriceUsd(Math.abs(value))}
    </Text>
  )
}
