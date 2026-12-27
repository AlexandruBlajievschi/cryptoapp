import { createLazyFileRoute, useLocation } from '@tanstack/react-router'
import { useMutation } from '@tanstack/react-query'
import {
  Alert,
  Badge,
  Button,
  Card,
  Group,
  List,
  Paper,
  SimpleGrid,
  Skeleton,
  Stack,
  Text,
  ThemeIcon,
  Title,
} from '@mantine/core'
import { IconCheck, IconExternalLink, IconX } from '@tabler/icons-react'
import { startCheckout } from '../api/billing'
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
}: {
  plan: 'Free' | 'Premium'
  current: boolean
}) {
  const premium = plan === 'Premium'
  const included = (
    <ThemeIcon
      size="sm"
      radius="xl"
      variant="light"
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
      variant="light"
      color="red.8"
      role="img"
      aria-label="Not included"
    >
      <IconX size={16} stroke={3} aria-hidden />
    </ThemeIcon>
  )

  return (
    <Card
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
        spacing="md"
        mt="lg"
        size="sm"
      >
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
    </Card>
  )
}

function Premium() {
  const { session, entitlements, isError, retry } = useEntitlements()
  const search = useLocation({ select: (location) => location.searchStr })
  const result = new URLSearchParams(search).get('checkout')
  return (
    <Stack maw={820} mx="auto" gap="lg">
      <Title order={1}>Compare plans</Title>
      <Text>
        Both plans include lessons, quizzes, saved progress and simulated
        trading.
      </Text>
      <SimpleGrid cols={{ base: 1, sm: 2 }} spacing="lg">
        <PlanCard plan="Free" current={entitlements?.plan === 'Free'} />
        <PlanCard plan="Premium" current={entitlements?.plan === 'Premium'} />
      </SimpleGrid>
      <Paper withBorder radius="md" p="lg">
        <Stack>
          {result === 'cancel' && (
            <Alert>Checkout canceled. You can try again below.</Alert>
          )}
          {session.isPending || session.isFetching ? (
            <Skeleton
              height={44}
              role="status"
              aria-label="Checking session details"
            />
          ) : session.isError ? (
            <Button onClick={() => void session.refetch()}>
              Retry sign-in check
            </Button>
          ) : !session.data ? (
            <SignInButton label="Sign in to upgrade" />
          ) : isError ? (
            <Alert color="red" title="Could not check your subscription">
              <Button mt="sm" onClick={() => void retry()}>
                Retry subscription check
              </Button>
            </Alert>
          ) : !entitlements ? (
            <Skeleton
              height={44}
              role="status"
              aria-label="Checking subscription"
            />
          ) : entitlements.isPremium ? (
            <Alert color="teal" title="Premium is active">
              {entitlements.cancelAtPeriodEnd ? 'Access ends' : 'Renews'} on{' '}
              <time dateTime={entitlements.currentPeriodEndUtc}>
                {new Date(entitlements.currentPeriodEndUtc).toLocaleDateString(
                  undefined,
                  { dateStyle: 'long' },
                )}
              </time>
            </Alert>
          ) : null}
          {/* Keep an in-flight Checkout mounted through same-account refreshes. */}
          {session.data && !entitlements?.isPremium && (
            <CheckoutButton
              key={session.data.id}
              available={entitlements?.plan === 'Free'}
            />
          )}
          <Text size="sm" c="dimmed" ta="center">
            Stripe Checkout uses test cards only. No real money is charged.
          </Text>
        </Stack>
      </Paper>
    </Stack>
  )
}

function CheckoutButton({ available }: { available: boolean }) {
  const checkout = useMutation({ mutationFn: startCheckout, retry: false })
  if (!available) return null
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
