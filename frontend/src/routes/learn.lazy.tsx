import { createLazyFileRoute } from '@tanstack/react-router'
import Learn from '../pages/Learn'

export const Route = createLazyFileRoute('/learn')({
  component: Learn,
})
