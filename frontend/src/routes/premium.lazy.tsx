import { createLazyFileRoute } from '@tanstack/react-router'
import Premium from '../pages/Premium'

export const Route = createLazyFileRoute('/premium')({
  component: Premium,
})
