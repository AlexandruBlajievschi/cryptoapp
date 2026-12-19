import { describe, expect, it } from 'vitest'
import { checkPassword } from '../../src/routes/account/-passwordRules'

describe('Registration password requirements', () => {
  it.each([
    ['Aa1!x', 'At least 6 characters'],
    ['abcd1!', 'One uppercase letter'],
    ['ABCD1!', 'One lowercase letter'],
    ['Abcde!', 'One number'],
    ['Abcde1', 'One symbol (e.g. !, @, #)'],
  ])('identifies the missing rule for %s', (value, label) => {
    expect(checkPassword(value).filter((rule) => !rule.met)).toEqual([
      { label, met: false },
    ])
  })

  it('accepts a password at the length boundary', () => {
    expect(checkPassword('Abcd1!').every((rule) => rule.met)).toBe(true)
  })
})
