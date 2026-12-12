import { createLazyFileRoute } from '@tanstack/react-router'
import Portfolio from '../pages/Portfolio'

export const Route = createLazyFileRoute('/portfolio')({
  component: Portfolio,
})
