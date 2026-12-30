import { useState } from 'react'
import { Anchor, Box, Container } from '@mantine/core'
import { Outlet } from '@tanstack/react-router'
import { AppHeader } from './components/AppHeader'
import { EntitlementsContext, usePlanState } from './lib/useEntitlements'
import { useSessionSync } from './lib/useSession'
import { WatchlistSelectionProvider } from './routes/watchlist/-WatchlistSelectionProvider'
import { shellColors } from './theme'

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
  useSessionSync()
  const plan = usePlanState()
  return (
    <EntitlementsContext value={plan}>
      <Box mih="100svh" c={shellColors.text}>
        <SkipLink />
        <AppHeader />
        <Box
          component="main"
          id="main-content"
          tabIndex={-1}
          py={32}
          style={{ overflowWrap: 'anywhere' }}
        >
          <Container>
            <WatchlistSelectionProvider>
              <Outlet />
            </WatchlistSelectionProvider>
          </Container>
        </Box>
      </Box>
    </EntitlementsContext>
  )
}

export default App
