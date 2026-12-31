import { useRef, useState } from 'react'
import {
  Anchor,
  Alert,
  Button,
  Group,
  Modal,
  Paper,
  Stack,
  Text,
  TextInput,
} from '@mantine/core'
import { Link } from '@tanstack/react-router'
import { useQueryClient } from '@tanstack/react-query'
import { submitTrade, type Trade } from '../../api/portfolio'
import type { MarketCoin } from '../../types/market'
import { formatPriceUsd, formatUtcTimestamp } from '../../lib/marketFormat'
import { HttpError } from '../../lib/http'
import { recheckSession, useSession } from '../../lib/useSession'
import { SignInButton } from '../../components/AppHeader'

export type TradeDraft = {
  id: number
  name: string
  symbol: string
  side: Trade['side']
  price: number
  time: string | null
  owned?: number
}

export function TradeButtons({
  name,
  onSelect,
  compact = false,
}: {
  name: string
  onSelect?: (side: Trade['side']) => void
  compact?: boolean
}) {
  return (
    <Group gap={6} wrap="nowrap" justify="end">
      <Button
        disabled={!onSelect}
        size={compact ? 'xs' : 'sm'}
        color="blue.9"
        aria-label={'Buy ' + name}
        onClick={() => onSelect?.('BUY')}
      >
        Buy
      </Button>
      <Button
        disabled={!onSelect}
        size={compact ? 'xs' : 'sm'}
        variant="default"
        aria-label={'Sell ' + name}
        onClick={() => onSelect?.('SELL')}
      >
        Sell
      </Button>
    </Group>
  )
}

export function CoinTrading({
  coin,
  isStale,
}: {
  coin: MarketCoin
  isStale: boolean
}) {
  const session = useSession()
  if (!session.isSuccess) return null
  if (!session.data)
    return (
      <div>
        <SignInButton label="Sign in to trade" />
      </div>
    )
  if (isStale) return <TradeButtons name={coin.name} />
  if (coin.priceUsd <= 0)
    return <Text size="sm">Trading requires a valid quote.</Text>
  return (
    <SignedInTrading
      key={session.data.id}
      userId={session.data.id}
      coin={coin}
    />
  )
}

function SignedInTrading({
  userId,
  coin,
}: {
  userId: string
  coin: MarketCoin
}) {
  const [side, setSide] = useState<Trade['side'] | null>(null)
  return (
    <>
      <TradeButtons name={coin.name} onSelect={setSide} />
      {side && (
        <TradeDialog
          userId={userId}
          draft={{
            ...coin,
            side,
            price: coin.priceUsd,
            time: coin.lastUpdatedUtc,
          }}
          onClose={() => setSide(null)}
        />
      )}
    </>
  )
}

function quantityError(raw: string, draft: TradeDraft) {
  if (!/^(?:\d+(?:\.\d*)?|\.\d+)$/.test(raw) || Number(raw) <= 0)
    return 'Enter a quantity greater than zero using a decimal point.'
  const [whole, fraction = ''] = raw.split('.')
  if (whole.replace(/^0+/, '').length > 12 || fraction.length > 16)
    return 'Use up to 12 whole digits and 16 decimal places.'
  if (
    draft.side === 'SELL' &&
    draft.owned !== undefined &&
    Number(raw) > draft.owned
  )
    return 'You cannot sell more than you hold.'
}

function tradeError(error: unknown) {
  const status = error instanceof HttpError ? error.status : 0
  switch (status) {
    case 400:
      return 'Check the quantity and try again. If this continues, refresh your session.'
    case 401:
      return 'Your account changed or your session expired. Sign in again.'
    case 404:
      return 'This coin is unavailable. Refresh its quote.'
    case 409:
      return 'Insufficient holdings. Enter a smaller quantity or check your portfolio.'
    case 503:
    case 504:
      return 'Market prices are temporarily unavailable. Please try again later.'
    default:
      return 'We could not confirm this trade. Check your transaction history before trying again.'
  }
}

export function TradeDialog({
  draft,
  userId,
  onClose,
  onRecorded,
}: {
  draft: TradeDraft
  userId: string
  onClose: () => void
  onRecorded?: () => void
}) {
  const client = useQueryClient()
  const [quantity, setQuantity] = useState('')
  const [attempted, setAttempted] = useState(false)
  const [failure, setFailure] = useState('')
  const [pending, setPending] = useState(false)
  const [receipt, setReceipt] = useState<Trade | null>(null)
  const locked = useRef(false)
  const action = draft.side === 'BUY' ? 'Buy' : 'Sell'
  const raw = quantity
    .trim()
    .replace(/^\.(?=\d)/, '0.')
    .replace(/^(\d+)\.$/, '$1')
  const error = quantityError(raw, draft)
  async function confirm() {
    if (locked.current) return
    setAttempted(true)
    if (error) return
    locked.current = true
    setPending(true)
    setFailure('')
    try {
      const result = await submitTrade(userId, draft.id, draft.side, raw)
      setReceipt(result)
      onRecorded?.()
      void client.invalidateQueries({ queryKey: ['portfolio', userId] })
    } catch (e) {
      locked.current = false
      setFailure(tradeError(e))
      if (e instanceof HttpError && e.status === 401)
        void recheckSession(client)
    } finally {
      setPending(false)
    }
  }
  return (
    <Modal
      opened
      centered
      radius="lg"
      size={440}
      padding="lg"
      xOffset={10}
      title={
        <Text fw={700} size="lg">
          {action} {draft.name}
        </Text>
      }
      onClose={() => {
        if (!pending) onClose()
      }}
      closeOnEscape={!pending}
      closeOnClickOutside={!pending}
      withCloseButton={!pending}
    >
      <Stack>
        <Text size="sm" c="blue.9">
          Virtual portfolio — no real assets or orders
        </Text>
        {receipt ? (
          <>
            <Alert
              color="teal"
              title={
                draft.side === 'BUY'
                  ? 'Virtual purchase confirmed'
                  : 'Virtual sale confirmed'
              }
              role="status"
            >
              {draft.side === 'BUY' ? 'Bought' : 'Sold'} {raw} {draft.symbol} at{' '}
              {formatPriceUsd(receipt.unitPriceUsd)} each.
            </Alert>
            <Group justify="space-between">
              <Text>Recorded total</Text>
              <Text fw={700}>{formatPriceUsd(receipt.totalUsd)}</Text>
            </Group>
            <Group justify="space-between">
              {!onRecorded && (
                <Anchor component={Link} to="/portfolio">
                  View portfolio
                </Anchor>
              )}
              <Button ml="auto" color="blue.9" onClick={onClose}>
                Done
              </Button>
            </Group>
          </>
        ) : (
          <form
            onSubmit={(event) => {
              event.preventDefault()
              void confirm()
            }}
          >
            <Stack>
              <Paper bg="gray.0" radius="md" p="md">
                <Group justify="space-between">
                  <Text size="sm">Reference price</Text>
                  <Text fw={700}>{formatPriceUsd(draft.price)}</Text>
                </Group>
                {draft.time && (
                  <Text size="xs" c="gray.7" mt={4}>
                    CoinMarketCap · {formatUtcTimestamp(Date.parse(draft.time))}
                  </Text>
                )}
              </Paper>
              <TextInput
                label={'Quantity (' + draft.symbol + ')'}
                data-autofocus
                inputMode="decimal"
                autoComplete="off"
                placeholder="0.00"
                description={
                  draft.owned !== undefined
                    ? 'You hold ' +
                      draft.owned.toLocaleString('en-US', {
                        maximumFractionDigits: 16,
                      }) +
                      ' ' +
                      draft.symbol
                    : undefined
                }
                value={quantity}
                disabled={pending}
                error={attempted && error}
                onChange={(event) => {
                  setQuantity(event.currentTarget.value)
                  setFailure('')
                }}
              />
              <Stack gap={4}>
                <Group justify="space-between">
                  <Text fw={500}>Estimated total</Text>
                  <Text fw={700} aria-live="polite">
                    {error ? '—' : formatPriceUsd(Number(raw) * draft.price)}
                  </Text>
                </Group>
                <Text size="xs" c="gray.7">
                  The final price may change when you confirm.
                </Text>
              </Stack>
              {failure && <Alert color="red">{failure}</Alert>}
              <Group justify="end" gap="xs">
                <Button
                  type="button"
                  variant="default"
                  disabled={pending}
                  onClick={onClose}
                >
                  Cancel
                </Button>
                <Button type="submit" color="blue.9" loading={pending}>
                  Confirm {action.toLowerCase()}
                </Button>
              </Group>
            </Stack>
          </form>
        )}
      </Stack>
    </Modal>
  )
}
