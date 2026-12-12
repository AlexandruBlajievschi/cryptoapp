import { createLazyFileRoute } from '@tanstack/react-router'

export const Route = createLazyFileRoute('/watchlist')({
  component: Watchlist,
})

function Watchlist() {
  return <h1>Welcome to your watchlist!</h1>
}
