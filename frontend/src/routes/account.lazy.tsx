import { createLazyFileRoute } from '@tanstack/react-router'
import Account from '../pages/Account'

export const Route = createLazyFileRoute('/account')({
  component: Account,
})
