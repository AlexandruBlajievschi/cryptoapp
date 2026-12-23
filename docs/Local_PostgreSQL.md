# Local PostgreSQL

This setup covers local PostgreSQL and the EF Core foundation for CG-015.
The backend registers `AppDbContext` with the PostgreSQL provider and includes
an initial migration for lessons and glossary terms (CG-011). Six lessons and
25 glossary terms are seeded locally; public lesson list and detail endpoints
read them from PostgreSQL.
See [learning content](Learning_Content.md) for the curriculum and update rules.

CG-016 adds the `AddAccountIdentity` migration. It creates seven Identity tables
in the existing database and unique indexes for normalized email and username.
No accounts are seeded. Rolling back that migration deletes the account tables.

## Virtual portfolio (CG-024)

The `AddVirtualPortfolios` migration allows one USD portfolio per account.
Transactions reference the portfolio and a positive CMC coin ID. Each records
BUY or SELL, positive quantity and unit price in USD (both `numeric(28,16)`),
and a UTC instant. Deleting the owner cascades to the portfolio and its history.
Rolling back this migration removes both portfolio tables and their data.

CG-031 adds `AddBillingSubscriptions`. Each Stripe subscription has one
account owner. The database enforces unique subscription and event IDs.
Rolling back drops both billing tables and their delivery history.
See the [sandbox verification queries](../README.md#stripe-webhooks-cg-031).

`PersistCheckoutAttempts` stores one Checkout attempt per account. Rolling it
back discards session references and retry keys. It preserves subscriptions
and processed webhook history.

Run `dotnet test backend.Test --filter FullyQualifiedName~VirtualPortfolioTests`
with Docker running for isolated PostgreSQL checks. For manual review on a
migrated local database, open psql as described below and inspect both tables.

```sql
\d "VirtualPortfolios"
\d "VirtualTransactions"
```

Check the unique owner index, both foreign keys, numeric precision, timestamp
type and side/positive-value constraints. In a disposable database with a test
account, run this transaction to check the stored history and an invalid side.
The final insert should fail the side constraint. Run ROLLBACK even on error.

```sql
BEGIN;
INSERT INTO "VirtualPortfolios" ("UserId", "QuoteCurrency")
SELECT "Id", 'USD' FROM "AspNetUsers" LIMIT 1
RETURNING "Id" AS portfolio_id \gset
INSERT INTO "VirtualTransactions"
    ("PortfolioId", "CmcCoinId", "Side", "Quantity", "UnitPriceUsd", "OccurredAtUtc")
VALUES (:portfolio_id, 1, 'BUY', 0.125, 80000.25, now()),
       (:portfolio_id, 1, 'SELL', 0.025, 81000.50, now());
SELECT * FROM "VirtualTransactions" WHERE "PortfolioId" = :portfolio_id ORDER BY "Id";
INSERT INTO "VirtualTransactions"
    ("PortfolioId", "CmcCoinId", "Side", "Quantity", "UnitPriceUsd", "OccurredAtUtc")
VALUES (:portfolio_id, 1, 'HOLD', 1, 80000, now());
ROLLBACK;
```

## Trade labels (CG-027)

`StoreTradeCoinIdentity` adds nullable `CoinName` and `CoinSymbol` columns to
`VirtualTransactions`. It fills in Bitcoin (1), Ethereum (1027) and Solana (5426)
for existing trades. Other legacy IDs remain unlabelled. New trades store both
fields from the server quote. Rolling back removes only these two columns.

## Requirements

Install Docker Desktop with Docker Compose and start its Linux container engine.
Run all commands below from the repository root, `D:\CryptoApp`.

```powershell
docker compose version
docker info
```

The service uses the official `postgres:18-bookworm` image. The major version is
pinned to 18; pulling this tag can receive minor/security updates. PostgreSQL 18
stores data under `/var/lib/postgresql/18/docker`, so the named volume is mounted
at `/var/lib/postgresql`, following the [official image instructions](https://hub.docker.com/_/postgres).
Do not change the major version on an existing volume without a database upgrade.

## Local configuration

If `.env` does not already exist, copy the template:

```powershell
Copy-Item .env.example .env
```

Edit `.env` and replace `POSTGRES_PASSWORD` with a local password. Do not overwrite
an existing `.env` when updating the project. This workspace may already have an
ignored `.env` with a generated password from initial setup; keep that file.

| Variable | Purpose | Example |
|---|---|---|
| `POSTGRES_DB` | Initial database | `cryptoguide` |
| `POSTGRES_USER` | Local database administrator | `cryptoguide` |
| `POSTGRES_PASSWORD` | Local administrator password | Choose locally |
| `POSTGRES_PORT` | Host port | `5432` |

`.env` is ignored by the root `.gitignore`; only `.env.example` is committed.
Compose rejects missing or empty database/user/password values. The database
port binds to `127.0.0.1` for local access. This local administrator account is
created by the official image and is not a future production application role.

Compose reads `.env`; the backend also reads it in Development using DotNetEnv.
The existing `POSTGRES_*` values are shared by both, without copying credentials
to user-secrets. The API defaults to host `127.0.0.1`; `POSTGRES_PORT` is the host
port, while the PostgreSQL container still listens internally on 5432.

## Start PostgreSQL, then the backend

With Docker Desktop's Linux engine running and the root `.env` configured, run
these commands from the repository root:

```powershell
docker compose up -d --wait postgres
dotnet run --project backend/backend.csproj --launch-profile http
```

Once PostgreSQL is running, `dotnet run` from `backend/` also starts the API.
Compose creates or starts the container and waits for its health check; the API
itself does not execute Docker commands or manage container readiness.
Existing named volumes are reused. After database data is deleted, Compose
initializes PostgreSQL and API startup can recreate the application schema and
seeded content. Other deleted data is not recovered by seeding.

`appsettings.Development.json` enables `Database:ApplyMigrationsOnStartup`.
`Program.cs` checks both the Development environment and this flag, then applies
pending migrations and runs the existing EF seeding hooks before accepting
requests. Repeated starts preserve IDs and avoid duplicate seeds. A database or
migration failure stops startup. PostgreSQL must already be reachable.

To skip startup migrations, pass `--Database:ApplyMigrationsOnStartup=false` to
`dotnet run`, or set `Database__ApplyMigrationsOnStartup=false`. Production does
not run startup migrations. Integration tests explicitly disable the flag and
apply migrations through their PostgreSQL Testcontainers fixture.

After reinstalling Docker Desktop, restart your IDE and terminals to refresh
PATH before using `docker` commands. No Docker API-version override is required.

## Configure the backend and apply migrations explicitly

The backend uses EF Core and the Npgsql provider, both version 11.0.0.
`Program.cs` loads the root `.env` in Development through `DatabaseConfiguration`.
It supports starting from either the repository root or `backend/`. The Npgsql
connection-string builder safely quotes credentials containing special characters.
No credentials are printed or copied into another file.

Normal configuration providers (including environment variables) override `.env`.
An explicit `ConnectionStrings__DefaultConnection` takes precedence over the
individual `POSTGRES_*` settings. Outside Development, supply that connection
string or the `POSTGRES_*` values as environment variables; `.env` is not loaded.
`POSTGRES_HOST` is optional and defaults to `127.0.0.1`.

Once PostgreSQL is healthy, apply the checked-in migration:

```powershell
# Install this version if dotnet-ef is not already installed.
dotnet tool install --global dotnet-ef --version 11.0.0
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project backend/backend.csproj
dotnet ef migrations list --project backend/backend.csproj
```

The initial migration creates `Lessons`, `GlossaryTerms` and EF's migration history
table. EF's seeding callbacks insert or update the six lessons and 25 glossary
terms after migrations. Development startup also applies migrations and seeding
when its configuration flag is enabled; these commands remain useful for tooling.
Using the `psql` connection described below, inspect the result with `\dt` and:

```sql
SELECT "MigrationId" FROM "__EFMigrationsHistory";
```

All 71 backend tests pass, including configuration-loading and credential-quoting
checks. EF tooling successfully loads the actual local `.env` and confirms the
model matches the initial migration. On 24 November 2026 the developer confirmed
the Docker container runs on port 5432 and the initial migration was applied,
then inspected the database through the container's `psql` terminal.

## Start and check

Validate the configuration without printing resolved credentials:

```powershell
docker compose config --quiet
docker compose up -d postgres
docker compose ps
docker compose logs --tail=30 postgres
```

The first start downloads the image and initializes the database. Wait until
`docker compose ps` reports `healthy`. The health check runs `pg_isready` every
five seconds. `up` alone does not prove initialization or authentication succeeded.

If the host port is occupied, choose another `POSTGRES_PORT` (for example `5433`)
in `.env`, then run `docker compose up -d postgres` again. If Docker reports a
daemon/pipe connection error, start Docker Desktop's Linux engine and retry.

## Connect

The image includes `psql`, so a host installation is optional. With the default
database and user from the template:

```powershell
docker compose exec postgres psql -U cryptoguide -d cryptoguide
```

If you changed `POSTGRES_USER` or `POSTGRES_DB`, substitute those values.
If you already opened the container's terminal in Docker Desktop, run only
`psql -U cryptoguide -d cryptoguide`; `docker compose exec` belongs in the host
terminal. Inside `psql`, `\dt` lists tables, `\d "Lessons"` describes the lesson
table, and `SELECT * FROM "__EFMigrationsHistory";` shows applied migrations.
Inside `psql`, run:

```sql
SELECT current_database(), current_user, version();
```

Exit with `\q`. The image permits local Unix-socket connections inside the
container without a password; that does not test password access from the host.

For a database GUI, use host `127.0.0.1`, the configured host port, and the
database/user/password from your own `.env`. With host `psql` installed, use:

```powershell
psql -h 127.0.0.1 -p 5432 -U cryptoguide -d cryptoguide -W
```

`-W` prompts for the password. Adjust port, user and database if customized.

## Verify persistence

Using the container's `psql` connection above, create a small verification row:

```sql
CREATE TABLE setup_persistence_check (id integer PRIMARY KEY, note text NOT NULL);
INSERT INTO setup_persistence_check VALUES (1, 'survives container recreation');
```

Exit `psql`, recreate the container, and wait for it to become healthy:

```powershell
docker compose up -d --force-recreate postgres
docker compose ps
```

Reconnect and run:

```sql
SELECT * FROM setup_persistence_check;
DROP TABLE setup_persistence_check;
```

The row should still exist before cleanup. This is a manual infrastructure
check, not an application migration or entity. Only create this table for the
check and remove it afterward.

## Stop and retained data

```powershell
docker compose stop postgres
docker compose start postgres
```

`docker compose down` removes the project's containers and network while keeping
the named `cryptoguide_postgres_data` volume. A later `up` reuses the saved data.
Avoid the `--volumes`/`-v` option on `down` unless you intend to erase the local
database. A named volume preserves container data; it is not a backup.

The image's database/user/password variables initialize an empty volume only.
Changing `.env` does not change the password or rename the database in an already
initialized volume. Use PostgreSQL commands for those changes.

## Verification performed

Verified in this workspace on 24 November 2026:

- `docker compose config --quiet` accepted the configuration.
- The container reached `healthy` and accepted a database connection.
- A verification row survived `up -d --force-recreate postgres`.
- A password-authenticated TCP connection read that row after recreation.
- The verification table was removed; that initial infrastructure check did not
  create application tables.
- `.env` is ignored by Git and its generated password was not printed.
- The developer subsequently confirmed Docker runs on port 5432 and the initial
  learning migration was applied, inspecting the database through `psql`.

The earlier verification used `127.0.0.1:5432`, matching the committed template.
The Windows service `postgresql-x64-17` previously occupied that port and was
stopped to free it for Docker. Its startup configuration was not changed; if
it starts again after a reboot, stop it before starting this container or choose
another host port in `.env`. The current ignored `.env` and Docker container
use the owner's preferred original port 5432. If the service is stopped but the
port remains occupied, check for a remaining Windows `postgres` process with
`netstat -ano -p tcp`; closing a client does not stop the database server.
