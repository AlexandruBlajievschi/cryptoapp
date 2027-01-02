
# CryptoApp

A cryptocurrency application with a .NET backend and frontend.

## Project Structure

- `backend/` - ASP.NET Core API
- `backend.Test/` - Backend unit tests, integration tests and HTTP test doubles
- `frontend/` - Frontend application
- `docs/` - Project documentation
- `docker-compose.yml` - Local PostgreSQL service and persistent volume

## Requirements

- .NET 11 SDK (11.0.100 or a newer patch in the same feature band)
- Node.js and npm (for the frontend)
- Docker Desktop with Docker Compose and Linux containers (for local PostgreSQL)
- Stripe CLI on PATH, signed in to the [project sandbox](#stripe-sandbox-cg-029)
- GNU Make (`make` on PATH; on Windows, install it and run from a terminal
  where `make`, `docker` and `dotnet` are available)

## Development commands

Install frontend dependencies once with `npm --prefix frontend install`. Then run
these commands from the repository root after configuring `.env` as
described in [Local PostgreSQL setup](docs/Local_PostgreSQL.md),
[CoinMarketCap setup](backend/README.md#local-secrets) and
[Stripe sandbox](#stripe-sandbox-cg-029).

```bash
make up
make test
```

`make up` starts PostgreSQL through Docker Compose, waits for it to be healthy,
then runs the backend at http://localhost:5123, Vite and the Stripe webhook
listener in parallel. Vite prints its local URL in the terminal. Backend development
startup applies migrations and seeds learning content. Press Ctrl+C to stop the
servers and listener. On Windows, a .NET launcher groups the processes from
each `make up` in a Windows Job Object. Exiting the launcher also closes
remaining child processes, including npm and Stripe wrappers. Separately
started services are unaffected. PostgreSQL keeps running. Use `docker compose down` to
stop it while retaining the database volume.

`make test` runs `dotnet test` for `backend.Test/backend.Test.csproj`. Docker must
be running for database integration tests, which create their own temporary
containers; the development database and API do not need to be running.

## Local verification

In Development, the API keeps selected provider and billing events in
`backend/logs/cryptoguide-YYYYMMDD.jsonl`. See [local log files](backend/README.md#local-provider-log-files-cg-040)
for filtering, retention and how to disable file logging.

For fixture-only checks, see [market request counts and quota recovery](backend/README.md#provider-observability-cg-040)
and [Stripe operations and webhook outcomes](backend/README.md#stripe-observability-cg-040).

Run these commands from the repository root. Make stops at the first failure
by default. Each tool prints its own results.

| Command | Checks |
|---|---|
| `make verify` | Both suites below, then the EF model check. Persistence tests run once as part of the backend suite. |
| `make verify-backend` | Release build and all backend tests |
| `make verify-frontend` | Test types, ESLint, Vitest, production build and Playwright using the project's worker settings |
| `make verify-persistence` | Release build, EF model check and backend tests matching Persistence, Downgrade or Migration |

Start Docker for backend tests. The model check requires the .NET 11 EF CLI
and compares the current model with the migration snapshot without updating
the database. For frontend checks, install dependencies and follow the
[browser setup](frontend/tests/README.md#run-the-tests). Keep port 4174 free.
Verification runs independently of `make up`. To check formatting separately,
run `npm --prefix frontend run format:check`.

## Local billing scenarios (CG-036)

Start Docker and run these checks from the repository root with the frontend
dependencies installed. The tests use disposable PostgreSQL databases, locally
signed events and fake Stripe responses. No Stripe login, listener or payment
is needed.

```powershell
dotnet test backend.Test/backend.Test.csproj -c Release --filter "FullyQualifiedName~Billing|FullyQualifiedName~StripeWebhookVerifier"
npm --prefix frontend test -- tests/components/premium.test.tsx
```

If PowerShell blocks `npm.ps1`, use `npm.cmd` in the second command.

Use the [billing scenario checklist](backend/README.md#billing-scenario-checks-cg-036)
to inspect payment recovery, cancellation, replay and rejected deliveries.
For the browser check, open `/premium?checkout=cancel` on Free and Premium
accounts. Confirm the cancellation message, unchanged plan and absence of an
automatic Checkout POST in the Network panel. Stop before starting a purchase.

## Stripe sandbox (CG-029)

**Live Stripe keys and real payments are forbidden in v1.** Stay in the Crypto Guide
sandbox. In Product catalog, add CryptoGuide Premium with an active flat-rate,
recurring USD 4.99 monthly price. Reuse the existing product and price if present.
See [Stripe's product guide](https://docs.stripe.com/products-prices/manage-prices).

Install the [Stripe CLI](https://docs.stripe.com/stripe-cli/install), then run
these commands with the IDs from the sandbox dashboard. Select the same sandbox
during login. The CLI login and the backend secret are configured separately.

```powershell
stripe login
stripe products retrieve <product-id>
stripe prices retrieve <price-id>
```

Replace the angle-bracket placeholders before running. Check both objects have
`livemode=false` and are active. The price must reference the product, with
`currency=usd`, `unit_amount=499`, and an interval of one month.

Copy the four empty Stripe entries from `.env.example` into the ignored root
`.env` if missing. Fill in `Stripe__ProductId` and `Stripe__PriceId` from the
catalog and `Stripe__SecretKey` from the sandbox's **Developers → API keys**.
Use the secret beginning with `sk_test_`. Keep all values out of Git and the
frontend. Never paste the key into chat, screenshots or shell commands.

For first-time setup, run `make stripe` and copy the displayed signing secret
to `Stripe__WebhookSecret` in the ignored root `.env`. Stop that listener with
Ctrl+C before running `make up`. On Windows, Make prefers `stripe.cmd`
when installed and falls back to `stripe.exe`. Use the same command for
login. Check for the listener's **Ready!** message before starting Checkout.
The API and frontend can keep running if the listener exits.

Development loads the file as a fallback. Process environment variables and
command-line settings take precedence. Restart the backend after changes.
With PostgreSQL running, use `dotnet run --project backend` to check startup.

- All four Stripe settings are required. If all are empty or absent, startup
  fails and reports all four missing fields. Tests supply fake settings.
- With both IDs set, an empty key or the dummy value `sk_live_rejected` must
  stop startup with a message naming `Stripe:SecretKey` without printing its value.
- Restore the sandbox settings and confirm startup succeeds. Startup checks
  formats locally. It makes no Stripe request and cannot verify key ownership.

## Local database

Follow [Local PostgreSQL setup](docs/Local_PostgreSQL.md) to configure the ignored
`.env` and start PostgreSQL with `docker compose up -d --wait postgres`.
Development `dotnet run` applies EF Core migrations and seeds lessons and
glossary terms automatically; it does not start containers.
See [learning content and seeding](docs/Learning_Content.md) for the six-lesson
curriculum and 25 locally maintained glossary entries.

## Backend

See the [backend development guide](backend/README.md) for API routes,
architecture, validation, error handling and test instructions.
Manual API requests are in [docs/api](docs/api).

Navigate to the backend project:

```bash
cd backend
```

Restore dependencies:

```bash
dotnet restore
```

Run the application:

```bash
dotnet run
```

## Frontend

Navigate to the frontend:

```bash
cd frontend
```

Install dependencies:

```bash
npm install
```

Start the development server:

```bash
npm run dev
```

## Hosted Premium Checkout (CG-030)

Run `make up` with the sandbox settings above. The default return origin is
`http://localhost:5173`. If Vite uses another port, set `Stripe__FrontendOrigin`
in the root `.env` to that exact origin without a trailing slash and restart
the backend. Keep the Premium page's USD 4.99 monthly copy aligned with the sandbox Price.

1. Open [/premium](http://localhost:5173/premium) as a guest. Sign in, then open
   DevTools Network and enable Preserve log.
2. Click **Upgrade to Premium**. Check for an empty POST to
   `/api/billing/checkout` returning 200 and a top-level navigation to
   `checkout.stripe.com`. Verify the sandbox product and USD 4.99 monthly price.
3. Use Stripe's back link to cancel. Expect `/premium?checkout=cancel`.
   Retry and compare session IDs in the two Checkout URLs. The open session
   should be reused. A different signed-in account should get a different ID.
4. In sandbox only, complete Checkout with Stripe's
   [test Visa](https://docs.stripe.com/testing) `4242 4242 4242 4242`,
   any future expiry and any three-digit CVC. Use fictional contact details.
   Expect `/premium?checkout=success`. Verify the subscription in the sandbox
   dashboard and compare its userId metadata to the id from `GET /api/me`.
   Card details should only go to Stripe. Keep session URLs private.
5. The return URL grants no access. Check the [confirmation and retry flow](frontend/README.md#checkout-returns-cg-0342).
   The page hides the upgrade button during confirmation and for active
   subscribers. A separately authorized direct Checkout POST should return
   409 for an active subscription or a completed Checkout awaiting its webhook,
   including after restarting the API and signing back in.

See [Billing.http](docs/api/Billing.http) for API checks and
[Checkout recovery](backend/README.md#checkout-recovery-cg-041) for retry behavior.

To reproduce a lost response without contacting Stripe, start Docker and run
`dotnet test backend.Test/backend.Test.csproj -c Release --filter FullyQualifiedName~CheckoutEndpointTests`.
In the debugger, follow `LostResponseRecoversOriginalSessionAfterRestart`
with the 20-minute case. The first request returns 503 after fake Stripe
creates a session. The restarted API must return the original URL with only
one distinct key. At 23 hours, `CachedServerErrorRequiresCompleteLookupBeforeNewKey`
checks that an incomplete lookup prevents a replacement.

In `FailedCancellationLookupPreservesAccessUntilExpiryAndAllowsReplay`,
inspect the signed delivery returning 503. Check that the plan stays Premium
until expiry, then becomes Free while `GET /api/watchlists` still returns 200.
Successful redelivery and its duplicate should produce one cancellation update.

## Stripe webhooks (CG-031)

`make up` already forwards the six supported sandbox events to
`http://localhost:5123/api/billing/webhook`. If you start the API separately,
run `make stripe` in another terminal. Keep just one listener running.
Check that its `whsec_` value matches `Stripe__WebhookSecret` in the ignored
root `.env`. Keep terminal output private. Restart the API after changing the
secret. Development startup applies `AddBillingSubscriptions` by default.

1. Send request 10 from [Billing.http](docs/api/Billing.http). Expect 400.
   Visit `/premium?checkout=success` directly. Neither action should change
   the results of the queries below or unlock Premium.
2. With a fresh app account, complete [sandbox Checkout](#hosted-premium-checkout-cg-030).
   Watch for 200 responses in the CLI. Use an actual app Checkout so the
   subscription carries the local account's `userId`.
3. Run these queries in [psql](docs/Local_PostgreSQL.md). Compare the user
   with `GET /api/me` (signed-in cookie, no body) and the customer, subscription,
   price, status and period end with the sandbox dashboard.

```sql
SELECT "UserId", "StripeCustomerId", "StripeSubscriptionId", "StripePriceId",
       "Status", "CurrentPeriodEndUtc", "CancelAtPeriodEnd"
FROM "BillingSubscriptions" ORDER BY "UpdatedAtUtc" DESC LIMIT 10;

SELECT "EventId", "EventType", "ProcessedAtUtc"
FROM "ProcessedStripeEvents" ORDER BY "ProcessedAtUtc" DESC LIMIT 20;
```

4. Schedule cancellation at period end for that test subscription. Verify
   the flag changes while the subscription remains active. Retrying Upgrade
   should still return 409. Cancel immediately in the sandbox and wait for
   the deletion webhook to return 200. Expect the same row to become `canceled`.
5. Reload the Premium page and click Upgrade again. If no other
   subscription is active or pending, expect a new Checkout URL. Complete
   the sandbox purchase and verify the same user now has both the old
   canceled row and a new active row with a different Stripe subscription ID.
6. Restart the API and repeat both queries. The records should persist.

## Missed subscription webhooks (CG-041.1)

For a repeatable local check, run Docker and
`dotnet test backend.Test/backend.Test.csproj -c Release --filter FullyQualifiedName~SubscriptionReconciliationTests`.
This uses isolated PostgreSQL databases, fake Stripe responses and a controlled clock.
It covers missed changes, account isolation, simultaneous webhooks, provider failures
and recovery without editing development rows.

The following optional manual checks require authorized sandbox access and a
disposable account. They change test subscriptions. Starting the API with
recovery enabled makes read-only Stripe requests for known subscriptions.

1. Follow the [webhook checks](#stripe-webhooks-cg-031) through the first active
   subscription. Confirm `GET /api/billing/entitlements` returns Premium and that
   this account has only one active subscription.
2. Stop the listener and API. In the Stripe sandbox schedule cancellation at
   period end. Keep PostgreSQL running. Start the API alone with
   `dotnet run --project backend`. Leave forwarding off and do not replay events.
3. Look for `SubscriptionRecovery` and a successful summary in the API logs.
   Check entitlements again and reload Premium. Expect Premium with the scheduled
   end date. Allow for the [scan duration](backend/README.md#subscription-recovery-cg-0411).
4. With forwarding still off, cancel immediately in the sandbox. Leave the API
   running for the next pass. Expect Free on reload and 403 from the development
   Premium check. Lessons and transaction history should remain available.
5. If the result stays stale, compare the signed-in account, stored subscription
   and sandbox state privately using the read-only queries above. Follow the
   backend troubleshooting guide below before restarting normal forwarding.
   A missing initial subscription needs verified webhook delivery.

See [recovery timing and failure diagnosis](backend/README.md#subscription-recovery-cg-0411).

## Stripe Customer Portal (CG-035)

These manual checks create sandbox sessions and change test subscriptions.
Use only an authorized sandbox and disposable accounts. Keep session links
private. Automated tests use fakes and need no Stripe credentials.

1. In the same Stripe sandbox as Checkout, save the default
   [portal configuration](https://docs.stripe.com/customer-management/integrate-customer-portal).
   Enable payment method updates and cancellation at period end. Leave
   plan switching disabled and use the standard Stripe billing domain.
   Keep [webhook forwarding](#stripe-webhooks-cg-031) running.
2. Complete sandbox Checkout with two different app accounts in separate
   browser profiles. Open **Manage subscription** on each Premium page.
   Compare each subscription with its own sandbox customer and the rows
   from the query above. Try the rejected overrides in [Billing.http](docs/api/Billing.http).
3. Schedule cancellation for one account. Return to the app and check
   **Access ends on** and continued Premium access. If the return precedes
   the signed update, use **Refresh subscription** after delivery. Verify
   the other account is unchanged. Reverse the cancellation and check
   **Renews on** after the next update.
4. On a disposable subscription, cancel immediately from the sandbox
   dashboard. Wait for the deletion webhook and reload. Expect Free and
   a new Checkout option. For a separate past-due test subscription,
   verify Free access with billing management available. Restore payment
   in the sandbox and confirm Premium only after an active update.
5. Block `/api/billing/portal-session` in browser developer tools and click
   **Manage subscription** on the remaining active account. Check the
   inline error, unchanged plan and navigation to lessons. Unblock and retry.

## Premium entitlements (CG-032)

Import [PremiumEntitlements.postman_collection.json](docs/api/PremiumEntitlements.postman_collection.json)
in Postman. Start the updated Development API at `http://localhost:5123` and
use a fresh localhost cookie jar with cookies enabled. Send requests in order
or run **one folder at a time** with cookie persistence enabled. Each folder
stops the runner. GET requests have no body. The collection handles antiforgery
tokens for POST requests.

1. Run folder 1. Both guest GETs return 401. The folder creates a disposable
   local account and signs in. Expect Free (200) and a denied Premium check
   (403), even with a forged user ID and Premium flag.
2. With the [sandbox listener](#stripe-webhooks-cg-031) running, send folder 2.
   A 200 here only creates or resumes a session. Open `data.checkoutUrl` from
   the response Body privately in a browser and complete sandbox Checkout.
   The subscription belongs to the account that requested the URL in Postman.
   Until payment and synchronization, expect Free (200) and a 403 Premium check.
   Wait for webhook delivery (200) before each subsequent check.
3. Run folder 3 with the same cookie. Expect Premium and a successful check (200).
4. Schedule cancellation at period end in Stripe sandbox. Run folder 4.
   Expect `cancelAtPeriodEnd: true` and continued access.
5. Cancel immediately and run folder 5. Expect Free and 403. Repeat folders
   2 and 3 to verify repurchase. Folder 5 also checks a confirmed past-due state.
6. To start with an existing local subscriber instead, use folder 6 while
   signed out with private local environment values for `cg32Email` and
   `cg32Password`. Run folder 3 or 4 as appropriate. Clear those overrides
   before using folder 1.
7. Folder 7 signs out and clears generated collection variables. The local
   account remains. Keep cookies, credentials and Checkout URLs private.

See the [access rules](backend/README.md#premium-entitlements-cg-032) for
status and expiry behavior.
