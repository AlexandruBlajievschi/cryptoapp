import { createLazyFileRoute } from '@tanstack/react-router'

export const Route = createLazyFileRoute('/premium')({
  component: Premium,
})

function Premium() {
  return <h1>Welcome to the premium features!</h1>
}
