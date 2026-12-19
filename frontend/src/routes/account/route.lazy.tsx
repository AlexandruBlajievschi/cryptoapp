import {
  Alert,
  Button,
  Paper,
  Skeleton,
  Stack,
  Text,
  Title,
} from '@mantine/core'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { createLazyFileRoute } from '@tanstack/react-router'
import { logout } from '../../api/auth'
import { sessionKey, useSession } from '../../lib/useSession'
import { AccountForm } from './-AccountForm'

export const Route = createLazyFileRoute('/account')({
  component: Account,
})

function Account() {
  const session = useSession()
  const client = useQueryClient()
  const signOut = useMutation({
    mutationFn: logout,
    // The cookie may already have expired when logout reaches the server.
    onSettled: () => client.invalidateQueries({ queryKey: sessionKey }),
  })

  return (
    <Paper maw={440} mx="auto" p="lg" radius="md" withBorder>
      {session.isPending ? (
        <Stack role="status" aria-label="Checking your session">
          <Skeleton height={32} width="48%" />
          <Skeleton height={16} width="76%" />
          <Skeleton height={36} />
        </Stack>
      ) : session.isError ? (
        <Alert color="red" title="Could not check your session">
          <Button
            mt="sm"
            loading={session.isFetching}
            onClick={() => void session.refetch()}
          >
            Try again
          </Button>
        </Alert>
      ) : session.data ? (
        <Stack>
          <Title order={1}>My account</Title>
          <Text>{session.data.email}</Text>
          {signOut.isError && (
            <Alert color="red">Could not log out. Please try again.</Alert>
          )}
          <Button loading={signOut.isPending} onClick={() => signOut.mutate()}>
            Log out
          </Button>
        </Stack>
      ) : (
        <AccountForm />
      )}
    </Paper>
  )
}
