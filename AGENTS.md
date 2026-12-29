# CryptoApp project instructions

CryptoGuide is a learning app for cryptocurrency beginners. It combines public
market data and lessons with personal watchlists, simulated portfolios and
sandbox Premium subscriptions. The developer is learning by building it.

## Find the relevant context

- [Project guide](README.md) covers setup, services and local workflows.
- [Product backlog](docs/CryptoGuide_Product_Backlog.md) defines scope. Use
  section 5 for architecture, 6 for ordered tickets, 7 for the Definition of
  Done and 8 for the teaching agreement.
- [Backend guide](backend/README.md) describes the ASP.NET Core API. Look in
  `backend/Features/` for feature code and `backend.Test/` for tests and fakes.
  See [PostgreSQL setup](docs/Local_PostgreSQL.md) for EF Core persistence and
  [learning content](docs/Learning_Content.md) for seeded lessons and quizzes.
- [Frontend guide](frontend/README.md) covers the React and TypeScript app.
  See [frontend tests](frontend/tests/README.md) for Vitest and Playwright
  conventions and [API examples](docs/api/) for manual verification.

Read the relevant sections and inspect current code and tests. Flag material
differences between the ticket, documentation and implementation.

## Work with the developer

- Answer questions directly. A request for an explanation or review does not
  authorize code changes. For learning questions, start with a focused hint
  or a small example unless the developer asks for a full solution.
- Explain meaningful choices, trade-offs and how to verify the result. Point
  out mistaken assumptions with evidence. Separate requirements, proposals
  and unresolved decisions.
- Use clear Markdown. Skip examples when the requirement is clear. Use one
  repository example for a pattern or a few input and expected outcome pairs
  when several cases need clarification. Choose by need, independent of size.

## Prepare and implement tickets

Work on one feature ticket at a time. Use the
[ticket preparation skill](.agents/skills/cryptoapp-prepare-ticket/SKILL.md)
for preparation, revisions and resuming a reviewed plan.

1. For "Prepare ticket <ID>" or "Prepare the next ticket", read the ticket,
   dependencies, relevant code and tests. For "next", explain the selection
   using backlog order, current work and evidence of completion.
2. Present the full Markdown plan **in chat only**. Include numbered steps
   in dependency order. For each step, identify what changes, where, why and
   how to check it. Cover every acceptance criterion. Keep small plans short.
3. Flag open decisions and sensitive actions. Include a short new-chat prompt
   that refers to the ticket and the plan the developer can paste with it.
   Stop for review. During preparation and revisions, leave files, branches
   and ticket status unchanged. Never save a per-ticket plan to the repository.
4. "Implement it" or "Implement the prepared ticket" authorizes implementation
   of the latest reviewed chat plan. Apply the developer's revisions. If the
   target is unclear or a new chat lacks the plan, ask for the missing context.
   Explain any necessary deviation from the reviewed steps.

## Use the relevant skill

- [Ticket review](.agents/skills/cryptoapp-review-ticket/SKILL.md) for readiness,
  acceptance evidence and remaining work.
- [API endpoints](.agents/skills/cryptoapp-add-endpoint/SKILL.md) for backend
  routes, contracts, validation and endpoint tests.
- [Persistence](.agents/skills/cryptoapp-change-persistence/SKILL.md) for EF Core
  models, PostgreSQL migrations and repeatable seeding.
- [Provider integration](.agents/skills/cryptoapp-integrate-provider/SKILL.md)
  for external clients, Stripe webhooks and provider failure handling.

## Implementation boundaries

- Inspect the working tree and preserve unrelated edits. Follow existing
  feature patterns. Keep changes focused and introduce abstractions only
  when the current problem warrants them.
- Prioritize readable, explicit and maintainable code. Keep related
  behavior together, make business rules visible and introduce
  abstractions only when they provide a concrete benefit.
- Apply the [readability-first skill](.agents/skills/readability-first/SKILL.md)
  when implementing features, fixing bugs or refactoring application
  code. Preserve correctness and existing protections when simplifying.
- Validate input and enforce ownership and Premium access on the server.
  Derive identity from authentication. A Checkout redirect cannot grant access.
- Trades are simulated only. Use Stripe sandbox only. Never execute real
  orders, move funds or enable live billing.
- Identify any proposed credential use, external write or billable action,
  including sandbox mutations. Confirm authorization covers the action before
  proceeding. Keep secrets out of source, logs, prompts and client responses.
  Use local fixtures and fake providers for automated checks.

## Verification and Git

- Follow [branch and commit conventions](docs/Conventional_Commits.md).
  Before feature implementation, use a dedicated feature branch based on
  updated `main`. Preserve existing work when resuming a ticket.
- Follow [local verification](README.md#local-verification). During development
  run the relevant `make verify-backend`, `make verify-persistence` or
  `make verify-frontend`. Run `make verify` before final feature review.
- Update affected documentation. Report observed results by criterion,
  failures, skipped checks and reproducible manual acceptance steps.
- Keep the ticket in review while developer acceptance is pending. Mark Done
  only when the backlog's Definition of Done is met. Change backlog status
  only when authorized.
- Wait for explicit authorization before committing, pushing, merging or
  deleting branches.
