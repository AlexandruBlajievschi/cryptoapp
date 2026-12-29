import { IconPlus } from '@tabler/icons-react'
import { useState } from 'react'
import {
  Button,
  Group,
  Modal,
  NativeSelect,
  Stack,
  Text,
  TextInput,
} from '@mantine/core'
import type { useWatchlist } from './-useWatchlist'
import { useCreateWatchlist } from './-watchlistQueries'
import { creationMessage } from './-watchlistMessages'
import { HttpError } from '../../lib/http'

type State = ReturnType<typeof useWatchlist>

export function WatchlistSelector({
  state,
  manage = false,
}: {
  state: State
  manage?: boolean
}) {
  const { plan, canManage, lists, list, select, pending } = state
  if (plan.isError)
    return (
      <Stack gap={4}>
        <Text size="sm">
          Could not verify your plan. Only My Watchlist is available.
        </Text>
        <Button variant="light" onClick={() => void plan.retry()}>
          Retry plan check
        </Button>
      </Stack>
    )
  if (!canManage || !list || (lists.length < 2 && !manage)) return null
  return (
    <Group align="end" gap="sm" maw="100%">
      {lists.length > 1 && (
        <NativeSelect
          label={manage ? 'Watchlist' : undefined}
          aria-label="Watchlist"
          maw="100%"
          w={manage ? 220 : { base: 128, xs: 220 }}
          value={String(list.id)}
          disabled={pending}
          onChange={(event) => select(Number(event.currentTarget.value))}
          data={lists.map((item) => ({
            value: String(item.id),
            label: lists.some(
              (other) => other.id !== item.id && other.name === item.name,
            )
              ? item.name + ' (#' + item.id + ')'
              : item.name,
          }))}
        />
      )}
      {manage && (
        <Text size="sm" py={7}>
          {lists.length} of 5 lists
        </Text>
      )}
    </Group>
  )
}

export function CreateWatchlist({ state }: { state: State }) {
  const create = useCreateWatchlist(state.session.data?.id)
  const denied =
    create.error instanceof HttpError && create.error.status === 403
  if (denied && !state.canManage)
    return (
      <Text role="alert" c="red.8">
        {creationMessage(create.error)}
      </Text>
    )
  if (state.plan.entitlements?.isPremium === false) return null

  return <CreateForm create={create} state={state} />
}

function CreateForm({
  state,
  create,
}: {
  state: Pick<State, 'lists' | 'select' | 'canManage'>
  create: ReturnType<typeof useCreateWatchlist>
}) {
  const { lists, select, canManage } = state
  const [opened, setOpened] = useState(false)
  const [name, setName] = useState('')
  const limit = lists.length >= 5
  const message = creationMessage(create.error)
  function close() {
    if (create.isPending) return
    setOpened(false)
    setName('')
    create.reset()
  }
  if (!canManage) return null
  return (
    <>
      <Button
        leftSection={<IconPlus size={18} aria-hidden />}
        disabled={limit || create.isPending}
        onClick={() => setOpened(true)}
      >
        New watchlist
      </Button>
      <Modal opened={opened} onClose={close} title="New watchlist" centered>
        <form
          onSubmit={(event) => {
            event.preventDefault()
            if (!name.trim() || limit || create.isPending) return
            create.mutate(name, {
              onSuccess: (created) => {
                select(created.id)
                setOpened(false)
                setName('')
              },
            })
          }}
        >
          <Stack>
            <TextInput
              label="Watchlist name"
              required
              maxLength={100}
              data-autofocus
              value={name}
              onChange={(event) => setName(event.currentTarget.value)}
            />
            {message && (
              <Text role="alert" c="red.8">
                {message}
              </Text>
            )}
            <Group justify="end">
              <Button
                variant="default"
                disabled={create.isPending}
                onClick={close}
              >
                Cancel
              </Button>
              <Button
                type="submit"
                disabled={!name.trim() || limit}
                loading={create.isPending}
              >
                Create
              </Button>
            </Group>
          </Stack>
        </form>
      </Modal>
    </>
  )
}
