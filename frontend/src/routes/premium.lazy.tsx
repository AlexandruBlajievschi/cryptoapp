import { createLazyFileRoute, useLocation } from '@tanstack/react-router'
import { useMutation } from '@tanstack/react-query'
import {
  Alert,
  Badge,
  Button,
  Paper,
  Skeleton,
  Stack,
  Text,
  Title,
} from '@mantine/core'
import { IconExternalLink } from '@tabler/icons-react'
import { startCheckout } from '../api/billing'
import { SignInButton } from '../components/AppHeader'
import { HttpError } from '../lib/http'
import { useSession } from '../lib/useSession'

export const Route = createLazyFileRoute('/premium')({
  component: Premium,
})

function Premium() {
  const session = useSession()
  const search = useLocation({ select: (location) => location.searchStr })
  const result = new URLSearchParams(search).get('checkout')
  return (
    <Paper withBorder radius="md" p="xl" maw={480} mx="auto" mt="xl">
      <Stack gap="md">
        <Badge variant="light">Stripe sandbox</Badge>
        <Title order={1}>Premium</Title>
        <Text size="xl" fw={600}>
          $4.99 USD per month
        </Text>
        <Text c="dimmed">
          Try a monthly subscription in Stripe Checkout. Use a test card only.
          No real money is charged.
        </Text>
        {result === 'cancel' && (
          <Alert>Checkout canceled. You can try again below.</Alert>
        )}
        {result === 'success' && (
          <Alert>
            Welcome back from Checkout. This return does not confirm payment or
            activate Premium.
          </Alert>
        )}
        {session.isPending ? (
          <Skeleton height={44} />
        ) : session.isError ? (
          <Button onClick={() => void session.refetch()}>
            Retry sign-in check
          </Button>
        ) : session.data ? (
          <CheckoutButton key={session.data.id} />
        ) : (
          <SignInButton label="Sign in to upgrade" />
        )}
      </Stack>
    </Paper>
  )
}

function CheckoutButton() {
  const checkout = useMutation({ mutationFn: startCheckout, retry: false })
  const status =
    checkout.error instanceof HttpError ? checkout.error.status : null
  return (
    <>
      {checkout.isError && (
        <Alert color="red">
          {status === 409
            ? 'You already have a subscription or a payment is being confirmed. If you just canceled, try again shortly.'
            : status === 401
              ? 'Your session expired. Sign in again to continue.'
              : 'Unable to open Checkout. Please try again later.'}
        </Alert>
      )}
      <Button
        size="md"
        color="blue.9"
        loading={checkout.isPending}
        rightSection={<IconExternalLink size={18} aria-hidden />}
        onClick={() =>
          checkout.mutate(undefined, {
            onSuccess: (url) => window.location.assign(url),
          })
        }
      >
        Upgrade to Premium
      </Button>
    </>
  )
}
