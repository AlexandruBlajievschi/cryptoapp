import { createLazyFileRoute } from '@tanstack/react-router'

export const Route = createLazyFileRoute('/portfolio')({
  component: Portfolio,
})

function Portfolio() {
  return <h1>Welcome to your portfolio!</h1>
}
