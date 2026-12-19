// Keep these checks in sync with ASP.NET Core Identity's password policy.
const rules = [
  {
    label: 'At least 6 characters',
    test: (value: string) => value.length >= 6,
  },
  {
    label: 'One uppercase letter',
    test: (value: string) => /[A-Z]/.test(value),
  },
  {
    label: 'One lowercase letter',
    test: (value: string) => /[a-z]/.test(value),
  },
  { label: 'One number', test: (value: string) => /[0-9]/.test(value) },
  {
    label: 'One symbol (e.g. !, @, #)',
    test: (value: string) => /[^A-Za-z0-9]/.test(value),
  },
]

export function checkPassword(value: string) {
  return rules.map(({ label, test }) => ({ label, met: test(value) }))
}
