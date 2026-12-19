import { useState, type FormEvent } from 'react'
import {
  Alert,
  Button,
  Checkbox,
  Group,
  Modal,
  PasswordInput,
  Stack,
  TextInput,
  Title,
} from '@mantine/core'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { login, register } from '../../api/auth'
import { HttpError } from '../../lib/http'
import { sessionKey } from '../../lib/useSession'
import { checkPassword } from './-passwordRules'
import { PasswordRequirements } from './-PasswordRequirements'

export function AccountForm({ inModal = false }: { inModal?: boolean }) {
  const client = useQueryClient()
  const [registering, setRegistering] = useState(false)
  const [created, setCreated] = useState(false)
  const [email, setEmail] = useState('')
  const [validEmail, setValidEmail] = useState(false)
  const [password, setPassword] = useState('')
  const [confirmation, setConfirmation] = useState('')
  const [rememberMe, setRememberMe] = useState(false)

  function switchForm() {
    setRegistering(!registering)
    setCreated(false)
    setPassword('')
    setConfirmation('')
    setRememberMe(false)
    submit.reset()
  }

  const submit = useMutation({
    mutationFn: () => {
      const credentials = { email: email.trim(), password }
      return registering
        ? register(credentials)
        : login({ ...credentials, rememberMe })
    },
    gcTime: 0,
    onSuccess: async () => {
      if (registering) {
        switchForm()
        setCreated(true)
      } else {
        await client.invalidateQueries({ queryKey: sessionKey })
      }
    },
  })

  const checks = checkPassword(password)
  const mismatch = password !== confirmation
  const fields =
    registering && submit.error instanceof HttpError
      ? submit.error.errors
      : undefined
  const emailError = fields?.Email?.length
    ? 'Unable to register with this email address.'
    : undefined
  const passwordError = Array.isArray(fields?.Password)
    ? fields.Password.filter((message) => typeof message === 'string').join(' ')
    : undefined
  const blocked =
    registering &&
    (!validEmail ||
      !password ||
      mismatch ||
      !checks.every((check) => check.met) ||
      Boolean(emailError || passwordError))
  const invalidLogin =
    !registering &&
    submit.error instanceof HttpError &&
    submit.error.status === 401

  function updatePassword(value: string) {
    setPassword(value)
    if (submit.isError) submit.reset()
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!submit.isPending && !blocked) submit.mutate()
  }

  const action = registering ? 'Create account' : 'Log in'
  return (
    <form onSubmit={handleSubmit}>
      <Stack>
        {inModal ? (
          <Group wrap="nowrap" gap={4}>
            <Group gap={4} justify="center" flex={1} wrap="nowrap">
              {['Log in', 'Register'].map((label, index) => {
                const active = registering === (index === 1)
                return (
                  <Button
                    key={label}
                    type="button"
                    aria-pressed={active}
                    aria-label={label + ' form'}
                    variant="subtle"
                    size="md"
                    px="sm"
                    radius={0}
                    color={active ? 'blue.9' : 'gray.7'}
                    style={{
                      borderBottom: active
                        ? '3px solid var(--mantine-color-blue-7)'
                        : '3px solid transparent',
                    }}
                    disabled={submit.isPending}
                    onClick={() => {
                      if (!active) switchForm()
                    }}
                  >
                    {label}
                  </Button>
                )
              })}
            </Group>
            <Modal.CloseButton aria-label="Close account dialog" />
          </Group>
        ) : (
          <Title order={1}>{action}</Title>
        )}
        {created && (
          <Alert color="green">Account created. Log in to continue.</Alert>
        )}
        <TextInput
          autoFocus={inModal}
          data-autofocus={inModal || undefined}
          size="md"
          label="Email"
          type="email"
          autoComplete="email"
          required
          maxLength={256}
          value={email}
          error={
            registering && email && !validEmail
              ? 'Enter a valid email address.'
              : emailError
          }
          onChange={(event) => {
            setEmail(event.currentTarget.value)
            setValidEmail(event.currentTarget.validity.valid)
            if (submit.isError) submit.reset()
          }}
        />
        {registering ? (
          <>
            <PasswordRequirements
              value={password}
              onChange={updatePassword}
              checks={checks}
              error={passwordError}
            />
            <PasswordInput
              size="md"
              label="Confirm password"
              required
              autoComplete="new-password"
              value={confirmation}
              onChange={(event) => setConfirmation(event.currentTarget.value)}
              error={
                mismatch && confirmation ? 'Passwords do not match.' : undefined
              }
            />
          </>
        ) : (
          <>
            <PasswordInput
              size="md"
              label="Password"
              required
              autoComplete="current-password"
              value={password}
              onChange={(event) => updatePassword(event.currentTarget.value)}
            />
            <Checkbox
              label="Remember me"
              checked={rememberMe}
              onChange={(event) => setRememberMe(event.currentTarget.checked)}
            />
          </>
        )}
        {submit.error && !emailError && !passwordError && (
          <Alert color="red">
            {invalidLogin
              ? 'Invalid email or password.'
              : 'Could not complete your request. Please try again.'}
          </Alert>
        )}
        <Button
          type="submit"
          size="md"
          color="blue.9"
          disabled={blocked}
          loading={submit.isPending}
        >
          {action}
        </Button>
        {!inModal && (
          <Button
            type="button"
            variant="subtle"
            disabled={submit.isPending}
            onClick={switchForm}
          >
            {registering ? 'Back to login' : 'Register'}
          </Button>
        )}
      </Stack>
    </form>
  )
}
