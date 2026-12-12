import { createLazyFileRoute } from '@tanstack/react-router'

export const Route = createLazyFileRoute('/learn')({
  component: Learn,
})

function Learn() {
  return <h1>Welcome to the learning page!</h1>
}
