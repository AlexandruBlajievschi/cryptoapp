import { StrictMode } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { createRoot } from 'react-dom/client'
import { RouterProvider } from '@tanstack/react-router'
import '@mantine/core/styles.css'
import { useReducedMotion } from '@mantine/hooks'
import { reducedMotionTheme, theme } from './theme'
import { MantineProvider } from '@mantine/core'
import { router } from './router'

const queryClient = new QueryClient()

function Root() {
  const reduceMotion = useReducedMotion(undefined, {
    getInitialValueInEffect: false,
  })
  return (
    <MantineProvider theme={reduceMotion ? reducedMotionTheme : theme}>
      <QueryClientProvider client={queryClient}>
        <RouterProvider router={router} />
      </QueryClientProvider>
    </MantineProvider>
  )
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <Root />
  </StrictMode>,
)
