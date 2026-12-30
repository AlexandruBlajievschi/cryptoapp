import { createLazyFileRoute, useLocation } from '@tanstack/react-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { recheckSession } from '../lib/useSession'
import {
  Alert,
  Badge,
  Button,
  Card,
  Group,
  List,
  Loader,
  SimpleGrid,
  Skeleton,
  Stack,
  Text,
  ThemeIcon,
  Title,
} from '@mantine/core'
import { IconCheck, IconExternalLink, IconX } from '@tabler/icons-react'
import { startCheckout, startPortal } from '../api/billing'
import { SignInButton } from '../components/AppHeader'
import { HttpError } from '../lib/http'
import { useEntitlements } from '../lib/useEntitlements'

export const Route = createLazyFileRoute('/premium')({
  component: Premium,
})

const premiumFeatures = [
  'Portfolio allocation',
  'Total cost basis',
  'Unrealised gain or loss in USD',
  'CSV export of simulated trades',
]

function PlanCard({
  plan,
  current,
  children,
}: {
  plan: 'Free' | 'Premium'
  current: boolean
  children?: React.ReactNode
}) {
  const premium = plan === 'Premium'
  const included = (
    <ThemeIcon
      size="sm"
      radius="xl"
      variant="filled"
      color="green.9"
      role="img"
      aria-label="Included"
    >
      <IconCheck size={16} stroke={3} aria-hidden />
    </ThemeIcon>
  )
  const excluded = (
    <ThemeIcon
      size="sm"
      radius="xl"
      variant="filled"
      color="red.8"
      role="img"
      aria-label="Not included"
    >
      <IconX size={16} stroke={3} aria-hidden />
    </ThemeIcon>
  )

  return (
    <Card
      component="article"
      aria-label={plan + ' plan'}
      withBorder
      radius="lg"
      padding="lg"
      shadow={premium ? 'sm' : undefined}
    >
      <Card.Section
        bg={premium ? 'blue.9' : 'gray.1'}
        c={premium ? 'white' : 'dark.9'}
        p="lg"
      >
        <Group justify="space-between" gap="xs">
          <Title order={2} size="h3">
            {plan}
          </Title>
          {current && (
            <Badge variant="white" color="blue.9">
              Current plan
            </Badge>
          )}
        </Group>
        <Group align="baseline" gap="xs" mt="xs">
          <Text fz={36} fw={800} lh={1.2}>
            {premium ? '$4.99' : '$0'}
          </Text>
          <Text size="sm">USD per month</Text>
        </Group>
      </Card.Section>
      <List
        aria-label={plan + ' features'}
        icon={included}
        spacing={6}
        mt="lg"
        size="sm"
      >
        <List.Item>Lessons</List.Item>
        <List.Item>Quizzes</List.Item>
        <List.Item>Saved progress</List.Item>
        <List.Item>Simulated trading</List.Item>
        <List.Item>
          {premium
            ? '5 watchlists with up to 50 coins each'
            : '1 watchlist with up to 10 coins'}
        </List.Item>
        <List.Item>Average buy price per holding</List.Item>
        <List.Item>Unrealised gain or loss in %</List.Item>
        {premiumFeatures.map((feature) => (
          <List.Item key={feature} icon={premium ? included : excluded}>
            {feature}
          </List.Item>
        ))}
      </List>
      {premium && (
        <Stack mt="auto" pt="lg" gap="sm">
          {children}
          <Text size="sm" c="dimmed" ta="center">
            Stripe Checkout uses test cards only. No real money is charged.
          </Text>
        </Stack>
      )}
    </Card>
  )
}

function Premium() {
  const search = useLocation({ select: (location) => location.searchStr })
  const result = new URLSearchParams(search).get('checkout')
  return <PlanComparison key={result} result={result} />
}

function PlanComparison({ result }: { result: string | null }) {
  const {
    session,
    displayPlan,
    portalReturn,
    entitlements,
    isError,
    retry,
    waiting,
    timedOut,
  } = useEntitlements()
  const successReturn = result === 'success'
  if (waiting || (successReturn && session.isPending)) {
    const label = waiting
      ? 'Confirming your Premium subscription'
      : 'Checking session details'
    return (
      <Stack
        mih="70svh"
        align="center"
        justify="center"
        ta="center"
        gap="lg"
        role="status"
        aria-label={label}
      >
        <Loader size="xl" aria-hidden />
        <Title order={1} size="h2">
          {label}…
        </Title>
        {waiting && (
          <Text c="dimmed">
            We’ll check for up to 30 seconds. You can leave this page at any
            time.
          </Text>
        )}
      </Stack>
    )
  }

  const checkingSession = session.isPending || session.isFetching
  return (
    <Stack maw={820} mx="auto" gap="lg">
      <Title order={1} ta="center">
        Compare plans
      </Title>
      {result === 'cancel' && (
        <Alert>Checkout canceled. Your plan hasn't changed.</Alert>
      )}
      {checkingSession && !displayPlan ? (
        <Skeleton
          height={44}
          role="status"
          aria-label="Checking session details"
        />
      ) : session.isError ? (
        <Button onClick={() => void session.refetch()}>
          Retry sign-in check
        </Button>
      ) : timedOut ? (
        <Alert title="We're still waiting for confirmation">
          <Text>
            Your subscription hasn't been confirmed yet. You can check again
            without starting another payment.
          </Text>
          <Button mt="sm" onClick={() => void retry()}>
            Check again
          </Button>
        </Alert>
      ) : isError ? (
        <Alert color="red" title="Could not check your subscription">
          <Button mt="sm" onClick={() => void retry()}>
            Retry subscription check
          </Button>
        </Alert>
      ) : session.data && !displayPlan ? (
        <Skeleton
          height={44}
          role="status"
          aria-label="Checking subscription"
        />
      ) : null}
      {portalReturn && session.data && displayPlan && !isError && (
        <Alert title="Back from Stripe">
          Changes can take a moment to appear.
          <Button ml="sm" variant="subtle" onClick={() => void retry()}>
            Refresh subscription
          </Button>
        </Alert>
      )}
      <SimpleGrid cols={{ base: 1, sm: 2 }} spacing="lg">
        <PlanCard plan="Free" current={displayPlan?.plan === 'Free'} />
        <PlanCard plan="Premium" current={displayPlan?.plan === 'Premium'}>
          {session.isSuccess && !checkingSession && !session.data && (
            <SignInButton label="Sign in to upgrade" />
          )}
          {displayPlan?.isPremium && (
            <Text ta="center" size="sm">
              {displayPlan.cancelAtPeriodEnd ? 'Access ends on' : 'Renews on'}{' '}
              {new Date(displayPlan.currentPeriodEndUtc).toLocaleDateString(
                'en-GB',
                {
                  dateStyle: 'long',
                },
              )}
            </Text>
          )}
          {session.data && displayPlan && (
            <BillingButton
              key={
                session.data.id +
                (displayPlan.canManageBilling ? ':portal' : ':checkout')
              }
              portal={displayPlan.canManageBilling}
              available={
                !!entitlements &&
                (entitlements.canManageBilling || !entitlements.isPremium)
              }
            />
          )}
        </PlanCard>
      </SimpleGrid>
    </Stack>
  )
}

function BillingButton({
  available,
  portal,
}: {
  available: boolean
  portal: boolean
}) {
  const client = useQueryClient()
  const action = useMutation({
    mutationFn: portal ? startPortal : startCheckout,
    retry: false,
    onError: (error) => {
      if (error instanceof HttpError && error.status === 401)
        void recheckSession(client)
    },
  })
  if (!available) return null
  const status = action.error instanceof HttpError ? action.error.status : null
  return (
    <>
      {action.isError && (
        <Alert color="red">
          {status === 401
            ? 'Your session expired. Sign in again to continue.'
            : portal
              ? 'Unable to open subscription management. Please try again later.'
              : status === 409
                ? 'You already have a subscription or a payment is being confirmed. If you just canceled, try again shortly.'
                : 'Unable to open Checkout. Please try again later.'}
        </Alert>
      )}
      <Button
        size="md"
        color="blue.9"
        loading={action.isPending}
        rightSection={<IconExternalLink size={18} aria-hidden />}
        onClick={() =>
          action.mutate(undefined, {
            onSuccess: (url) => window.location.assign(url),
          })
        }
      >
        {portal ? 'Manage subscription' : 'Upgrade to Premium'}
      </Button>
    </>
  )
}
