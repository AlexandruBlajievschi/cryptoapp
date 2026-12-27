---
name: cryptoapp-integrate-provider
description: Add or change a CryptoApp external provider integration, including CoinMarketCap, Alternative.me and Stripe sandbox billing. Use for provider contracts, clients, webhooks and failure behavior; not unrelated endpoint or database work.
---

# Integrate a CryptoApp provider

Read the relevant ticket and external-provider decisions in
[the backlog](../../../docs/CryptoGuide_Product_Backlog.md). The planned providers
are CoinMarketCap for market data, Alternative.me for sentiment and Stripe for
sandbox billing. Comparative/optional providers are not automatic fallbacks.

Check current official provider documentation for the exact operation, SDK/API
version, authentication, rate limits and applicable usage terms. Treat historical
prices/quotas in the backlog as dated evidence, not current guarantees. This skill
does not authorize creating accounts, publishing data or making live payments.

## Choose the integration shape

For HTTP data providers, inspect the existing client under
`backend/Infrastructure/ExternalApis/CoinMarketCap`, its models, mapper and tests.
Use a typed HttpClient where appropriate; keep provider models separate from
feature DTOs and map only the fields needed by our API. For Stripe, prefer the
official supported .NET SDK where it fits; do not force SDK operations into a
copied market HTTP-client design.

Keep business decisions in the feature service. Register dependencies/configuration
using the project's existing approach. Store credentials outside Git, validate
required settings without logging their values, and pass cancellation tokens.

## Handle failure deliberately

- Distinguish caller cancellation from provider timeout. Bound outbound work.
- Define behavior for 429, authentication failures, other HTTP failures, malformed
  payloads and missing data. Inspect the global exception handler before extending
  mappings; market-specific 502/503/504 behavior need not fit every provider.
- Respect provider retry guidance. Retry only suitable transient operations with
  bounded attempts; payment mutations need appropriate idempotency before retry.
- Add caching, circuit breakers or fallback providers only within agreed scope.
  Avoid unverified fallbacks and silent zero values for unavailable market data.
- Log useful status/timing information without credentials, raw payment details
  or unnecessary personal data. Do not expose internal provider errors to clients.
- For Alternative.me, preserve the backlog's attribution and unavailable-data
  requirements in both API/UI handoff and acceptance tests.

## Stripe-specific rules

Use sandbox/test configuration only for v1. Hosted Checkout handles payment data.
Derive the user from authentication; use server-configured prices and trusted
subscription state. Do not accept client-controlled amounts, arbitrary customer
IDs or Premium flags. A success redirect is not proof of payment.

For webhooks, verify signatures against the raw body before processing. Persist
event identity and enforce duplicate handling appropriate to the ticket. Design
for retries and out-of-order events; reconcile authoritative subscription state
when needed. Protect entitlements and customer-portal ownership on the server.
Follow the provider's acknowledgement/error contract rather than blindly returning
our normal `{ data: ... }` envelope.

## Verify and document

Run `make verify-backend` and, for UI changes, `make verify-frontend` with
controlled responses. Keep live provider checks separate.

Automated tests use fake HTTP handlers, an appropriate SDK boundary or deterministic
signed webhook payloads, and isolated PostgreSQL when persistence matters. Never
depend on billable provider calls in the normal test suite. Test success, failures,
timeouts/cancellation and malformed data where relevant; billing tests also cover
invalid signatures, duplicates, ownership and event ordering when in scope.

Document local configuration without secrets, API/SDK assumptions, attribution,
sandbox setup and controlled manual checks. Verify any requested provider-side
mutation is authorized before executing it. Report what was simulated versus
actually exercised against the provider.
