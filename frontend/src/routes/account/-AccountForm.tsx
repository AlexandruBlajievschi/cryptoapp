import { useState, type FormEvent } from 'react'
import {
  Alert,
  Button,
  Checkbox,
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

export function AccountForm() {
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
        <Title order={1}>{action}</Title>
        {created && (
          <Alert color="green">Account created. Log in to continue.</Alert>
        )}
        <TextInput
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
        <Button type="submit" disabled={blocked} loading={submit.isPending}>
          {action}
        </Button>
        <Button
          type="button"
          variant="subtle"
          disabled={submit.isPending}
          onClick={switchForm}
        >
          {registering ? 'Back to login' : 'Register'}
        </Button>
      </Stack>
    </form>
  )
}
