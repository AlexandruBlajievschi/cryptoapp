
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
- GNU Make (`make` on PATH; on Windows, install it and run from a terminal
  where `make`, `docker` and `dotnet` are available)

## Development commands

Install frontend dependencies once with `npm --prefix frontend install`. Then run
these commands from the repository root after configuring `.env` as
described in [Local PostgreSQL setup](docs/Local_PostgreSQL.md).

```bash
make up
make test
```

`make up` starts PostgreSQL through Docker Compose, waits for it to be healthy,
then runs the backend at http://localhost:5123 and the frontend Vite development
server in parallel. Vite prints its local URL in the terminal. Backend development
startup applies migrations and seeds learning content. Press Ctrl+C to stop both
app servers; PostgreSQL keeps running. Use `docker compose down` to stop it while retaining
the database volume.

`make test` runs `dotnet test` for `backend.Test/backend.Test.csproj`. Docker must
be running for database integration tests, which create their own temporary
containers; the development database and API do not need to be running.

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
