import type { ReactNode } from 'react'
import { Anchor, Stack, Text } from '@mantine/core'

export function MarketFooter({ children }: { children?: ReactNode }) {
  return (
    <Stack
      component="footer"
      align="center"
      gap="sm"
      px="lg"
      py="lg"
      bg="gray.0"
      ta="center"
    >
      <Text size="sm" c="gray.7" maw={900} lh={1.7}>
        <Text component="span" fw={600}>
          24h change
        </Text>{' '}
        is the price movement over the last day.{' '}
        <Text component="span" fw={600}>
          Market cap
        </Text>{' '}
        is the coin price multiplied by its circulating supply.
      </Text>
      {children}
      <Stack gap={4} align="center">
        <Text size="xs" c="gray.7">
          Source:{' '}
          <Anchor
            href="https://coinmarketcap.com/"
            target="_blank"
            rel="noreferrer"
            fw={600}
            c="gray.7"
            underline="always"
          >
            CoinMarketCap
          </Anchor>{' '}
          &middot; USD quotes
        </Text>
        <Text size="xs" c="gray.7">
          For learning and exploration. No real trades are placed here.
        </Text>
      </Stack>
    </Stack>
  )
}
