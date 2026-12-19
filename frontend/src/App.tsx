import { useState } from 'react'
import {
  Anchor,
  Box,
  Container,
  Divider,
  Group,
  NavLink,
  Text,
} from '@mantine/core'
import { Link, Outlet } from '@tanstack/react-router'
import { useSession } from './lib/useSession'
import { shellColors } from './theme'

const destinations = [
  { to: '/', label: 'Home' },
  { to: '/account', label: 'Account' },
  { to: '/dashboard', label: 'Dashboard' },
  { to: '/learn', label: 'Learn' },
  { to: '/portfolio', label: 'Portfolio' },
  { to: '/premium', label: 'Premium' },
  { to: '/watchlist', label: 'Watchlist' },
] as const

function SkipLink() {
  const [focused, setFocused] = useState(false)
  return (
    <Anchor
      href="#main-content"
      pos="absolute"
      top={focused ? 8 : -100}
      left={16}
      px="md"
      py="sm"
      bg="white"
      c={shellColors.activeText}
      style={{ zIndex: 10 }}
      onFocus={() => setFocused(true)}
      onBlur={() => setFocused(false)}
    >
      Skip to content
    </Anchor>
  )
}

function App() {
  const session = useSession()
  const guest = session.isSuccess && session.data === null
  return (
    <Box mih="100svh" c={shellColors.text}>
      <SkipLink />
      <Box component="header" bg={shellColors.header} py="md">
        <Container>
          <Text fz={24} fw={700} mb="sm" lh={1.5}>
            CryptoGuide
          </Text>
          <Box component="nav" aria-label="Main navigation">
            <Group
              component="ul"
              gap={8}
              m={0}
              p={0}
              style={{ listStyle: 'none' }}
            >
              {destinations.map(({ to, label }) => (
                <li key={to}>
                  <NavLink
                    renderRoot={(props) => (
                      <Link
                        {...props}
                        to={to}
                        activeOptions={{ exact: to === '/' }}
                        activeProps={{
                          style: {
                            backgroundColor: shellColors.activeBackground,
                            color: shellColors.activeText,
                            textDecoration: 'underline',
                            textUnderlineOffset: '0.2em',
                          },
                        }}
                      />
                    )}
                    label={
                      to === '/account' && guest ? 'Log in / Register' : label
                    }
                    mih={44}
                    px={12}
                    py={8}
                    bdrs={6}
                    styles={{
                      label: { fontSize: 'inherit', fontWeight: 'inherit' },
                    }}
                  />
                </li>
              ))}
            </Group>
          </Box>
        </Container>
      </Box>
      <Divider color={shellColors.border} />
      <Box
        component="main"
        id="main-content"
        tabIndex={-1}
        py={32}
        style={{ overflowWrap: 'anywhere' }}
      >
        <Container>
          <Outlet />
        </Container>
      </Box>
    </Box>
  )
}

export default App
