import { Anchor, Box, Button, Skeleton, Stack, Text } from '@mantine/core'
import { IconStar, IconStarFilled } from '@tabler/icons-react'
import { Link } from '@tanstack/react-router'
import { WatchlistSelector } from './-WatchlistControls'
import { useWatchlist } from './-useWatchlist'
import { SignInButton } from '../../components/AppHeader'

export function WatchlistButton({ coinId }: { coinId: number }) {
  const state = useWatchlist()
  const { session, watchlist, list, full, message, pending, change } = state
  if (session.isError || watchlist.isError) {
    const failed = session.isError ? session : watchlist
    return (
      <Button variant="light" onClick={() => void failed.refetch()}>
        Retry watchlist
      </Button>
    )
  }
  if (session.isSuccess && !session.data)
    return (
      <div>
        <SignInButton label="Sign in to save" />
      </div>
    )
  if (!list)
    return (
      <Skeleton
        width={160}
        height={36}
        aria-label="Checking watchlist"
        role="status"
      />
    )
  const saved = list.coinIds.includes(coinId)
  const label = saved ? 'Remove from watchlist' : 'Add to watchlist'
  return (
    <>
      <WatchlistSelector state={state} />
      <Stack gap={4} align="start" maw="100%">
        {full && !saved ? (
          <Text fw={600} c="orange.9" role="status">
            Watchlist full ({list.coinIds.length}/{list.coinLimit})
          </Text>
        ) : (
          <Button
            aria-label={label}
            w={{ base: 128, xs: 220 }}
            px="xs"
            variant="light"
            color={saved ? 'teal' : 'blue'}
            c={saved ? 'teal.9' : 'blue.9'}
            leftSection={
              saved ? (
                <IconStarFilled size={20} aria-hidden />
              ) : (
                <IconStar size={20} aria-hidden />
              )
            }
            loading={pending}
            onClick={() =>
              change.mutate({ listId: list.id, coinId, remove: saved })
            }
          >
            <Box component="span" hiddenFrom="xs">
              {saved ? 'Remove' : 'Save'}
            </Box>
            <Box component="span" visibleFrom="xs">
              {label}
            </Box>
          </Button>
        )}
        {full && !saved && (
          <Anchor component={Link} to="/watchlist" size="sm" fw={600}>
            Manage watchlist
          </Anchor>
        )}
        {message && (
          <Text role="alert" size="sm" c="red.8" maw={240}>
            {message}
          </Text>
        )}
      </Stack>
    </>
  )
}
