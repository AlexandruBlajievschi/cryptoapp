import { expect, it } from './support/browserTest'

const email = 'learner@example.test'
const password = 'Example42!'

for (const rememberMe of [false, true]) {
  it(
    'registers, logs in and restores the session with rememberMe=' + rememberMe,
    async ({ page }) => {
      let signedIn = false
      let token = 0
      await page.route('**/api/me', (route) =>
        signedIn
          ? route.fulfill({ json: { data: { id: '1', email } } })
          : route.fulfill({ status: 401 }),
      )
      await page.route('**/api/auth/antiforgery', (route) =>
        route.fulfill({
          json: {
            data: {
              headerName: 'RequestVerificationToken',
              requestToken: String(++token),
            },
          },
        }),
      )
      for (const action of ['register', 'login', 'logout']) {
        await page.route('**/api/auth/' + action, (route) => {
          const request = route.request()
          expect(request.method()).toBe('POST')
          expect(request.headers().requestverificationtoken).toBe(String(token))
          if (action === 'register') {
            expect(request.postDataJSON()).toEqual({ email, password })
            return route.fulfill({ status: 201 })
          }
          if (action === 'login')
            expect(request.postDataJSON()).toEqual({
              email,
              password,
              rememberMe,
            })
          signedIn = action === 'login'
          return route.fulfill({ status: 204 })
        })
      }

      await page.goto('/')
      const button = (name: string) =>
        page.getByRole('button', { name, exact: true })
      const secret = page.getByLabel(/^Password/)
      await button('Sign in').click()
      await button('Register form').click()
      await page.getByLabel('Email').fill(email)
      await secret.fill(password)
      await page.getByLabel('Confirm password').fill('different')
      await expect(button('Create account')).toBeDisabled()
      await expect(page.getByText('Passwords do not match.')).toBeVisible()
      expect(token).toBe(0)
      await page.getByLabel('Confirm password').fill(password)
      await button('Create account').click()
      await expect(
        page.getByText('Account created. Log in to continue.'),
      ).toBeVisible()
      await expect(secret).toHaveValue('')
      await expect(page.getByLabel('Remember me')).not.toBeChecked()
      if (rememberMe) await page.getByLabel('Remember me').check()
      await secret.fill(password)
      await button('Log in').click()
      await expect(page.getByRole('dialog')).toBeHidden()
      await expect(page).toHaveURL('/')
      const account = page.getByRole('link', { name: 'Account' })
      await expect(account.locator('.tabler-icon-user')).toBeVisible()
      await account.press('Enter')
      await expect(page.getByText(email)).toBeVisible()
      await expect(page.getByRole('link', { name: 'Account' })).toBeVisible()
      await page.reload()
      await button('Log out').click()
      await expect(account).toHaveCount(0)
      await expect(button('Log in')).toBeVisible()
      expect(token).toBe(3)
      await page.reload()
      await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible()
    },
  )
}

it('recovers from a failed session check and hides internal login errors', async ({
  page,
}) => {
  await page.route('**/api/me', (route) => route.fulfill({ status: 500 }))
  await page.route('**/api/auth/antiforgery', (route) =>
    route.fulfill({
      json: {
        data: { headerName: 'RequestVerificationToken', requestToken: 'guest' },
      },
    }),
  )
  await page.route('**/api/auth/login', (route) =>
    route.fulfill({ status: 401, body: 'internal detail' }),
  )
  await page.goto('/account')
  const retry = page.getByRole('button', { name: 'Try again' })
  await expect(retry).toBeVisible()
  await page.route('**/api/me', (route) => route.fulfill({ status: 401 }))
  await retry.click()
  await page.getByLabel('Email').fill(email)
  await page.getByLabel(/^Password/).fill(password)
  await page.getByRole('button', { name: 'Log in' }).click()
  await expect(page.getByText('Invalid email or password.')).toBeVisible()
  await expect(page.getByText('internal detail')).toHaveCount(0)
})

it('syncs login and logout across tabs without polling or sharing account data', async ({
  page,
  context,
}) => {
  const other = await context.newPage()
  let signedIn = false
  let reads = 0
  for (const tab of [page, other]) {
    await tab.route('**/api/me', (route) => {
      reads++
      return signedIn
        ? route.fulfill({ json: { data: { id: 'alice', email } } })
        : route.fulfill({ status: 401 })
    })
    await tab.route('**/api/billing/entitlements', (route) =>
      route.fulfill({
        json: {
          data: {
            plan: 'Premium',
            canManageBilling: true,
            isPremium: true,
            currentPeriodEndUtc: '2099-01-01T00:00:00Z',
            cancelAtPeriodEnd: false,
          },
        },
      }),
    )
    await tab.goto('/account')
    await expect(tab.getByRole('button', { name: 'Log in' })).toBeVisible()
  }
  expect(reads).toBe(2)
  await page.route('**/api/auth/antiforgery', (route) =>
    route.fulfill({
      json: {
        data: { headerName: 'RequestVerificationToken', requestToken: 'test' },
      },
    }),
  )
  await page.route('**/api/auth/login', (route) => {
    signedIn = true
    return route.fulfill({ status: 204 })
  })
  await page.route('**/api/auth/logout', (route) => {
    signedIn = false
    return route.fulfill({ status: 204 })
  })
  await page.getByLabel('Email').fill(email)
  await page.getByLabel(/^Password/).fill(password)
  await page.getByRole('button', { name: 'Log in' }).click()
  await expect(other.getByText(email)).toBeVisible()
  await expect(other.locator('.tabler-icon-crown')).toBeVisible()
  await page.getByRole('button', { name: 'Log out' }).click()
  for (const tab of [page, other]) {
    await expect(tab.getByRole('button', { name: 'Log in' })).toBeVisible()
    await expect(tab.locator('.tabler-icon-crown')).toHaveCount(0)
    await expect(tab.getByText(email)).toHaveCount(0)
  }
  expect(reads).toBe(4)
})

it('rechecks a stale session on focus and detects expiry', async ({ page }) => {
  await page.clock.install()
  let reads = 0
  await page.route('**/api/me', (route) => {
    reads++
    return route.fulfill({ json: { data: { id: '1', email } } })
  })
  await page.goto('/account')
  await expect(page.getByText(email)).toBeVisible()
  const focus = () =>
    page.evaluate(() => window.dispatchEvent(new Event('visibilitychange')))
  await page.clock.fastForward(120_000)
  await focus()
  await focus()
  await page.evaluate(() => {
    window.dispatchEvent(new Event('offline'))
    window.dispatchEvent(new Event('online'))
  })
  await page.clock.fastForward(181_000)
  expect(reads).toBe(1)
  await page.route('**/api/me', (route) => route.fulfill({ status: 401 }))
  await focus()
  await expect(page.getByRole('button', { name: 'Log in' })).toBeVisible()
  await expect(page.getByText(email)).toHaveCount(0)
})

it('updates password requirements locally and blocks incomplete registrations', async ({
  page,
}) => {
  const requests: string[] = []
  page.on('request', (request) => {
    if (new URL(request.url()).pathname.startsWith('/api/auth/'))
      requests.push(request.url())
  })
  await page.goto('/account')
  await page.getByRole('button', { name: 'Register' }).click()
  const bar = page.getByRole('progressbar', { name: 'Requirements met' })
  const create = page.getByRole('button', { name: 'Create account' })
  const secret = page.getByLabel(/^Password/)
  await expect(bar.locator(':scope > *')).toHaveCount(5)
  await expect(bar).toHaveAttribute('aria-valuenow', '0')
  await expect(create).toBeDisabled()
  await page.getByLabel('Email').fill(email)
  await secret.fill('a')
  await expect(page.getByText('Too weak')).toBeVisible()
  await expect(bar).toHaveAttribute('aria-valuenow', '1')
  await secret.fill('Example42')
  await page.getByLabel('Confirm password').fill('Example42')
  await expect(bar).toHaveAttribute('aria-valuenow', '4')
  await expect(page.getByText(/Missing: One symbol/)).toBeVisible()
  await expect(create).toBeDisabled()
  await secret.press('Enter')
  await secret.fill(password)
  await expect(page.getByText('All requirements met')).toBeVisible()
  await expect(bar).toHaveAttribute('aria-valuenow', '5')
  await expect(create).toBeDisabled()
  await page.getByLabel('Confirm password').fill(password)
  await expect(create).toBeEnabled()
  await page.getByLabel('Email').fill('invalid')
  await expect(page.getByText('Enter a valid email address.')).toBeVisible()
  await expect(create).toBeDisabled()
  await page.getByLabel('Email').fill(email)
  await secret.fill('Example!')
  await expect(page.getByText(/Missing: One number/)).toBeVisible()
  await expect(create).toBeDisabled()
  await expect(page.getByText('All requirements met')).toHaveCount(0)
  expect(requests).toEqual([])
  await page.getByRole('button', { name: 'Back to login' }).click()
  await expect(bar).toHaveCount(0)
})

it('shows registration errors on their fields and clears them after editing', async ({
  page,
}) => {
  await page.route('**/api/auth/antiforgery', (route) =>
    route.fulfill({
      json: {
        data: { headerName: 'RequestVerificationToken', requestToken: 'guest' },
      },
    }),
  )
  await page.route('**/api/auth/register', (route) =>
    route.fulfill({
      status: 400,
      json: {
        detail: 'internal detail',
        errors: { Password: ['Choose a different password.'] },
      },
    }),
  )
  await page.goto('/account')
  await page.getByRole('button', { name: 'Register' }).click()
  await page.getByLabel('Email').fill(email)
  const secret = page.getByLabel(/^Password/)
  await secret.fill(password)
  await page.getByLabel('Confirm password').fill(password)
  const create = page.getByRole('button', { name: 'Create account' })
  await create.click()
  await expect(page.getByText('Choose a different password.')).toBeVisible()
  await expect(page.getByText('internal detail')).toHaveCount(0)
  await expect(create).toBeDisabled()
  await secret.fill(password + 'a')
  await page.getByLabel('Confirm password').fill(password + 'a')
  await expect(page.getByText('Choose a different password.')).toHaveCount(0)
  await page.route('**/api/auth/register', (route) =>
    route.fulfill({
      status: 400,
      json: { errors: { Email: ['Email rejected'] } },
    }),
  )
  await create.click()
  await expect(
    page.getByText('Unable to register with this email address.'),
  ).toBeVisible()
  await page.getByLabel('Email').fill('another@example.test')
  await expect(create).toBeEnabled()
})

it('retries a portal error and reflects a scheduled cancellation on return', async ({
  page,
}) => {
  let scheduled = false
  let posts = 0
  let reads = 0
  const portalUrl = 'https://billing.stripe.com/p/session/test'
  await page.route('**/api/me', (route) =>
    route.fulfill({ json: { data: { id: '1', email } } }),
  )
  await page.route('**/api/auth/antiforgery', (route) =>
    route.fulfill({
      json: {
        data: { headerName: 'RequestVerificationToken', requestToken: 'test' },
      },
    }),
  )
  await page.route('**/api/billing/entitlements', (route) => {
    reads++
    return route.fulfill({
      json: {
        data: {
          plan: 'Premium',
          isPremium: true,
          canManageBilling: true,
          currentPeriodEndUtc: '2099-12-24T12:00:00Z',
          cancelAtPeriodEnd: scheduled,
        },
      },
    })
  })
  await page.route('**/api/billing/portal-session', (route) => {
    expect(route.request().method()).toBe('POST')
    expect(route.request().postData()).toBeNull()
    expect(route.request().headers().requestverificationtoken).toBe('test')
    posts++
    return posts === 1
      ? route.fulfill({ status: 503 })
      : route.fulfill({ json: { data: { portalUrl } } })
  })
  await page.goto('/premium')
  const returnUrl = new URL('/premium?portal=return', page.url()).href
  await page.route('https://billing.stripe.com/**', (route) => {
    scheduled = true
    return route.fulfill({
      contentType: 'text/html',
      body: `<a href="${returnUrl}">Return to CryptoGuide</a>`,
    })
  })
  const manage = page.getByRole('button', { name: 'Manage subscription' })
  await expect(page.getByText(/Renews on/)).toBeVisible()
  await manage.press('Enter')
  await expect(
    page.getByText(/Unable to open subscription management/),
  ).toBeVisible()
  await expect(page.getByText(/Renews on/)).toBeVisible()
  await manage.click()
  await expect(page).toHaveURL(portalUrl)
  await page.getByText('Return to CryptoGuide').click()
  await expect(page.getByText(/Access ends on/)).toBeVisible()
  await expect(manage).toBeVisible()
  expect(posts).toBe(2)
  expect(reads).toBe(2)
})
