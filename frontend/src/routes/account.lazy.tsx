import { createLazyFileRoute } from '@tanstack/react-router'

export const Route = createLazyFileRoute('/account')({
  component: Account,
})

function Account() {
  return <h1>Welcome to your account!</h1>
}
