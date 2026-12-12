import { createLazyFileRoute } from '@tanstack/react-router'
import Watchlist from '../pages/Watchlist'

export const Route = createLazyFileRoute('/watchlist')({
  component: Watchlist,
})
