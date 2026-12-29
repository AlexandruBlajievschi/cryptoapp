import { lazy, Suspense, useState } from 'react'
import {
  ActionIcon,
  Box,
  Burger,
  Button,
  Flex,
  Container,
  Drawer,
  Group,
  Modal,
  NavLink,
  Skeleton,
  Text,
  Tooltip,
} from '@mantine/core'
import { IconCrown, IconUser } from '@tabler/icons-react'
import { Link } from '@tanstack/react-router'
import { useEntitlements } from '../lib/useEntitlements'
import { shellColors } from '../theme'

const AccountForm = lazy(async () => {
  const { AccountForm } = await import('../routes/account/-AccountForm')
  return { default: AccountForm }
})

const destinations = [
  { to: '/', label: 'Home' },
  { to: '/dashboard', label: 'Dashboard' },
  { to: '/learn', label: 'Learn' },
  { to: '/portfolio', label: 'Portfolio' },
  { to: '/watchlist', label: 'Watchlist' },
  { to: '/premium', label: 'Premium' },
] as const

function Navigation({ onSelect }: { onSelect?: () => void }) {
  return (
    <Flex
      component="nav"
      aria-label="Main navigation"
      gap={4}
      direction={onSelect ? 'column' : 'row'}
    >
      {destinations.map(({ to, label }) => (
        <NavLink
          key={to}
          label={label}
          variant="light"
          color="blue"
          w={onSelect ? '100%' : 'auto'}
          mih={44}
          px="sm"
          bdrs="md"
          styles={{ label: { fontWeight: 600 } }}
          renderRoot={(props) => (
            <Link
              {...props}
              to={to}
              activeOptions={{ exact: to === '/' }}
              onClick={onSelect}
            />
          )}
        />
      ))}
    </Flex>
  )
}

function AccountLink() {
  const { session, entitlements } = useEntitlements()
  const premium = entitlements?.isPremium
  if (session.isPending)
    return (
      <Skeleton
        width={84}
        height={44}
        radius="md"
        role="status"
        aria-label="Checking session"
      />
    )
  if (session.data)
    return (
      <Tooltip label={premium ? 'My Premium account' : 'My account'} withArrow>
        <ActionIcon
          aria-label="Account"
          aria-description={premium ? 'Premium' : undefined}
          size={44}
          radius="xl"
          variant="light"
          color={premium ? 'yellow' : 'blue'}
          c={premium ? '#865900' : undefined}
          renderRoot={(props) => <Link {...props} to="/account" />}
        >
          {premium ? (
            <IconCrown size={24} stroke={1.8} fill="#ffcc47" aria-hidden />
          ) : (
            <IconUser size={22} stroke={1.8} aria-hidden />
          )}
        </ActionIcon>
      </Tooltip>
    )
  if (session.isError)
    return (
      <Button
        h={44}
        fullWidth
        radius="md"
        color="blue.9"
        px="xs"
        renderRoot={(props) => <Link {...props} to="/account" />}
      >
        Account
      </Button>
    )
  return <SignInButton />
}

export function SignInButton({ label = 'Sign in' }: { label?: string }) {
  const [opened, setOpened] = useState(false)
  return (
    <>
      <Button
        type="button"
        h={44}
        fullWidth
        color="blue.9"
        radius="md"
        px="xs"
        aria-haspopup="dialog"
        onClick={() => setOpened(true)}
      >
        {label}
      </Button>
      <Modal.Root
        opened={opened}
        onClose={() => setOpened(false)}
        withinPortal
        centered
        size={460}
        radius="lg"
        padding="lg"
        xOffset={12}
        yOffset={16}
      >
        <Modal.Overlay backgroundOpacity={0.45} color="#172033" />
        <Modal.Content aria-label="Account access">
          <Modal.Body>
            <Suspense
              fallback={
                <Skeleton
                  height={280}
                  role="status"
                  aria-label="Loading sign in"
                />
              }
            >
              <AccountForm inModal />
            </Suspense>
          </Modal.Body>
        </Modal.Content>
      </Modal.Root>
    </>
  )
}

export function AppHeader() {
  const [opened, setOpened] = useState(false)
  const close = () => setOpened(false)
  return (
    <Box
      component="header"
      bg={shellColors.header}
      style={{ borderBottom: '1px solid ' + shellColors.border }}
    >
      <Container>
        <Group justify="space-between" wrap="nowrap" gap="xs" mih={72}>
          <Group gap="xs" wrap="nowrap">
            <Burger
              hiddenFrom="md"
              size="sm"
              opened={opened}
              onClick={() => setOpened(true)}
              aria-label="Open navigation"
              aria-expanded={opened}
            />
            <Text fw={750} fz={{ base: 18, sm: 23 }} lts={-0.6}>
              CryptoGuide
            </Text>
          </Group>
          <Box visibleFrom="md">
            <Navigation />
          </Box>
          <Group justify="flex-end" w={84}>
            <AccountLink />
          </Group>
        </Group>
      </Container>
      <Drawer
        opened={opened}
        onClose={close}
        title="CryptoGuide"
        size="18rem"
        closeButtonProps={{ 'aria-label': 'Close navigation' }}
      >
        <Navigation onSelect={close} />
      </Drawer>
    </Box>
  )
}
