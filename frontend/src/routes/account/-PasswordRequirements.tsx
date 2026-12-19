import { useId } from 'react'
import {
  Box,
  Group,
  PasswordInput,
  Stack,
  Text,
  VisuallyHidden,
} from '@mantine/core'
import { IconCircle, IconCircleCheck } from '@tabler/icons-react'

type Props = {
  value: string
  onChange: (value: string) => void
  checks: { label: string; met: boolean }[]
  error?: string
}

export function PasswordRequirements({
  value,
  onChange,
  checks,
  error,
}: Props) {
  const id = useId()
  const checksId = id + '-checks'
  const count = checks.filter((check) => check.met).length
  const total = checks.length
  const complete = count === total && !error
  const almost = count > total / 2
  const color = complete ? 'green.8' : almost && !error ? 'orange.9' : 'red.8'
  let status = almost ? 'Almost there' : 'Too weak'
  if (complete) status = 'All requirements met'
  if (error) status = 'Needs attention'

  return (
    <Stack gap={6}>
      <Group justify="space-between" gap={4}>
        <Text component="label" htmlFor={id} size="sm" fw={500}>
          Password
        </Text>
        <Text size="xs" fw={600} c={color} role="status">
          {value && status}
        </Text>
      </Group>
      <PasswordInput
        size="md"
        id={id}
        required
        autoComplete="new-password"
        value={value}
        onChange={(event) => onChange(event.currentTarget.value)}
        error={error || (value.length > 0 && !complete)}
        aria-describedby={error ? id + '-error ' + checksId : checksId}
      />
      <Group
        gap={6}
        grow
        wrap="nowrap"
        role="progressbar"
        aria-label="Requirements met"
        aria-valuenow={count}
        aria-valuemin={0}
        aria-valuemax={total}
      >
        {checks.map(({ label }, index) => (
          <Box
            key={label}
            h={5}
            bdrs="xl"
            bg={index < count ? color : 'gray.3'}
          />
        ))}
      </Group>
      <Stack id={checksId} gap={4} mt={4}>
        {checks.map(({ label, met }) => {
          const Icon = met ? IconCircleCheck : IconCircle
          return (
            <Group
              key={label}
              gap={6}
              wrap="nowrap"
              c={met ? 'green.8' : 'gray.7'}
            >
              <Icon size={16} aria-hidden="true" />
              <Text size="sm">
                <VisuallyHidden>{met ? 'Met: ' : 'Missing: '}</VisuallyHidden>
                {label}
              </Text>
            </Group>
          )
        })}
      </Stack>
    </Stack>
  )
}
