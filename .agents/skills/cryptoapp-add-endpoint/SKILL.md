---
name: cryptoapp-add-endpoint
description: Add or change a CryptoApp backend API endpoint using the existing feature folders, contracts, validation and test patterns. Use for endpoint implementation; use ticket review for acceptance assessment without implementation.
---

# Add a CryptoApp endpoint

## Establish scope

Find the repository root and read the relevant ticket in
[the backlog](../../../docs/CryptoGuide_Product_Backlog.md), including the teaching
agreement. Follow the user's current request: design discussions do not authorize
implementation, and implementation requests can authorize hands-on coding. Keep
one ticket in scope and explain meaningful design choices as work proceeds.

Read a similar controller, service, request, validator and test before editing.
Use [the backend guide](../../../backend/README.md) for existing behavior. Treat
existing code as an example to assess, not a requirement to copy every detail.

## Follow the project structure

- Keep code under `backend/Features/<Feature>`. Reuse the feature controller and
  service when the responsibility fits; inherit the existing `BaseApiController`.
- Put public response shapes in `Contracts` and database models in `Entities`.
  Follow the existing use-case folder pattern for requests and validators.
  `...Request` names incoming DTOs; `...Dto` names outgoing DTOs. Both transfer data.
- Keep HTTP concerns in the controller and feature workflows in services or small
  focused helpers. Query `AppDbContext` directly where appropriate. Add repositories,
  interfaces or generic abstractions only for a demonstrated need.
- Define the route, request, response and failure cases before implementing them.
  Match existing `{ data: ... }` success envelopes and Problem Details errors where
  applicable. Contract exceptions such as webhooks must follow their protocol.
- Project reads into response DTOs, use `AsNoTracking` for read-only EF queries,
  order collections explicitly and pass cancellation tokens through async calls.
  Keep answer keys, credentials and internal provider models out of read responses.

## Validate and protect

Use the existing explicit FluentValidation pattern for semantic input checks.
Database-dependent checks must use the actual relevant records. Explain errors
in terms of what the client can correct; prefer question/context labels where
they improve usability. JSON parsing errors can retain framework handling.
Decide unknown-property handling per contract; strict JSON parsing is not a
universal requirement and does not replace server-side business rules.

For user-owned data, derive identity from authentication, scope queries by that
identity and reject cross-user access. Apply the ticket's authorization and
antiforgery requirements. Never trust submitted scores, roles or entitlement flags.
Keep expected validation/not-found responses separate from unexpected failures;
inspect the existing global exception handler before extending error mappings.

## Verify and explain

Use `make verify-backend` for the Release build and backend suite.

Mirror feature folders under `backend.Test`. Use the shared API factory and
PostgreSQL fixture for database endpoints, and fake provider responses for outbound
calls. Test meaningful success and failure behavior, including ownership when relevant.
Run checks appropriate to the change; the root `make test` runs the backend suite.

Update `docs/api` with runnable examples and the backend guide when behavior changes.
Give the developer exact methods, URLs, request bodies and expected outcomes for
manual checks. Report what passed and what remains unverified. Do not mark a ticket
Done merely because automated tests pass; follow the backlog's acceptance criteria.
