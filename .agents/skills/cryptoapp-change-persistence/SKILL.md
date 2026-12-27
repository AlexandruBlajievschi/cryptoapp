---
name: cryptoapp-change-persistence
description: Change CryptoApp EF Core entities, PostgreSQL migrations or reproducible seed content while preserving data identity and existing seeding behavior. Use for persistence work, not unrelated API-only edits.
---

# Change CryptoApp persistence

## Read the current foundation

Read the relevant ticket in [the backlog](../../../docs/CryptoGuide_Product_Backlog.md),
[database setup](../../../docs/Local_PostgreSQL.md) and
[learning content](../../../docs/Learning_Content.md) when seeding is involved.
Inspect `AppDbContext`, current migrations, the affected entities and persistence
tests. Use the actual SDK and packages configured in the repo.

## Model and migrate

- Keep feature entities in `Features/<Feature>/Entities`. Use the current
  `Infrastructure/Persistence/AppDbContext` configuration style. Specify required
  relationships, sensible limits and uniqueness constraints from the domain rules.
- Use `decimal` for money/quantities and UTC timestamps where the ticket requires
  them. For owned records, model ownership and enforce it in queries as well.
- Generate migrations with EF tooling; inspect `Up`, `Down` and the model snapshot.
  Check for accidental drops, unrelated changes and data-loss risks. Prefer a new
  migration over rewriting one already shared or applied.
- Keep migrations aligned with the model. The project command is
  `dotnet ef migrations has-pending-model-changes --project backend/backend.csproj`.
  Do not substitute `EnsureCreated` for the migration workflow.

## Preserve the seeding contract

`Infrastructure/Persistence/LearningSeeder` is the current EF entry point. It checks
schema availability, validates the catalog, calls entity seeders in a deliberate
order and saves once. Feature seeders own loading and applying their content.
Inspect current code before extending this structure to another feature.

- Keep reproducible content in version-controlled seed files and load it through
  the catalog. Validate content before changing tracked records.
- Keep synchronous and asynchronous EF hooks supported. Share their update logic;
  propagate cancellation on async paths and avoid blocking async calls.
- Preserve existing IDs. Current matching keys are lesson slug, glossary term,
  quiz slug, question order within a quiz and option order within a question.
  Renaming or reordering identity keys needs a deliberate data migration.
- Repeated runs insert missing entries and update owned content. Preserve unrelated
  rows; removing a catalog entry does not implicitly authorize deleting stored data.
- Guard seed queries by the migration that introduced their tables, including
  downgrade paths. Let the entry point save all changes together.

## Verify safely

Run `make verify-persistence` for the EF model check and focused migration
and seeding tests. The full `make verify` includes the model check and all backend tests.

Use `backend.Test/TestDoubles/PostgreSqlFixture` and the existing persistence tests
to verify real PostgreSQL migrations, seed contents, repeatability and ID preservation.
Cover changed downgrade behavior when relevant. Reuse meaningful existing tests
for pure refactors rather than adding tests that only enforce file organization.

Keep test databases isolated from development. Do not reset the local database,
delete Docker volumes or reveal `.env` values as part of routine verification.
If the running API locks build outputs, use a separate ignored artifacts directory
instead of stopping the user's process without authorization.

Update setup/content documentation for changed behavior. State whether migrations
were tested in temporary databases or applied to development; never imply both.
