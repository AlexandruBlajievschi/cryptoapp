import { act, render } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MantineProvider } from '@mantine/core'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import {
  createMemoryHistory,
  createRouter,
  RouterProvider,
} from '@tanstack/react-router'
import { afterEach } from 'vitest'
import { theme } from '../../src/theme'
import { routeTree } from '../../src/routeTree.gen'

const activeClients: QueryClient[] = []
afterEach(() => {
  activeClients.forEach((client) => client.clear())
  activeClients.length = 0
})

// Render the real app routes with a fresh cache, rather than mocking router/query hooks.
export async function renderPage(path = '/dashboard') {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })
  activeClients.push(queryClient)
  const router = createRouter({
    routeTree,
    history: createMemoryHistory({ initialEntries: [path] }),
    defaultPendingMinMs: 0,
  })
  const user = userEvent.setup()
  render(
    <MantineProvider theme={theme} env="test">
      <QueryClientProvider client={queryClient}>
        <RouterProvider router={router} />
      </QueryClientProvider>
    </MantineProvider>,
  )
  await act(async () => {
    await router.load()
  })
  return { user, router, queryClient }
}
