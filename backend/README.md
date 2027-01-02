## Backend development

Requires .NET 11 SDK. Run these commands from the repository root.

Local PostgreSQL is configured using the root `docker-compose.yml`.
See [database setup and persistence checks](../docs/Local_PostgreSQL.md).
`AppDbContext` is registered with the PostgreSQL EF Core provider. Configure
the root `.env` with the same `POSTGRES_*` settings Compose uses. Development
startup applies migrations automatically after you start PostgreSQL with Compose.
The backend reads this file in
Development. Configure the required [CoinMarketCap key](#local-secrets)
and [Stripe sandbox settings](../README.md#stripe-sandbox-cg-029)
in the same file. No user-secrets copy is required. Existing market API tests do not
require Docker.

### Learning persistence foundation (CG-015 / CG-011)

`Infrastructure/Persistence/AppDbContext.cs` exposes `Lessons` and `GlossaryTerms`.
The initial migration creates these real education tables: lessons have a unique
slug, title, content and sort order; glossary entries have a unique term and a
definition. Required strings are non-null database columns, with explicit length
limits for slugs, titles and terms. Uniqueness uses PostgreSQL's default
case-sensitive comparison; normalize lesson slugs when implementing writes/seeds.
Lesson reads should order by `SortOrder`, then `Id` for deterministic ties.

Services can inject `AppDbContext` directly; no repository layer is introduced.
The PostgreSQL provider brings EF Core runtime dependencies; the Design package
supports migration commands and is private to the backend project.

CG-011 now includes six original lessons, 25 curated glossary terms, repeatable
offline seeding and response DTOs. See [learning content and seeding](../docs/Learning_Content.md)
for the full curriculum, glossary and update rules. CG-012 adds public lesson
list and detail endpoints.
The developer confirmed the container runs on the original port
5432 and the initial migration was applied on 24 November 2026, then inspected
the database through the container's `psql` terminal.
`appsettings.Development.json` enables `Database:ApplyMigrationsOnStartup`.
Before serving requests, `Program.cs` applies pending EF migrations and runs
the existing learning seeder against the configured database. Both
synchronous and asynchronous EF seeding hooks are
registered; repeated runs preserve row IDs and do not create duplicate entries.

### Run the API

From the repository root, `make up` starts PostgreSQL, waits for it to be healthy,
and runs the API. The equivalent commands are:

```powershell
docker compose up -d --wait postgres
dotnet run --project backend/backend.csproj --launch-profile http
```

Run the commands above from the repository root. Once PostgreSQL is running,
you can also run `dotnet run` from `backend/`. Docker Compose manages containers
and retained volumes; the API does not launch Docker or manage container health.
Migration or database-connection failures stop API startup. Repeated starts
preserve lesson IDs and avoid duplicate seed entries.

Startup migrations require both Development and the configuration flag to be
enabled. To skip them, pass `--Database:ApplyMigrationsOnStartup=false` to
`dotnet run`, or set `Database__ApplyMigrationsOnStartup=false` in the environment.
Production does not perform startup migrations. `dotnet ef database update`
remains available for explicit migration work. Tests explicitly disable the
startup flag and migrate their isolated Testcontainers databases in the fixture.

Market endpoint: http://localhost:5123/api/market/coins

### Run backend tests

From the repository root, use `make test`, or run the underlying command directly:

```powershell
dotnet test backend.Test/backend.Test.csproj
```

Integration tests start the API in a test host; you do not need
to run the API separately. Database-backed integration tests require Docker
with Linux containers. Testcontainers starts a temporary `postgres:18-bookworm`
container (the same image as development) on a dynamically assigned port. The
development Compose database does not need to be running. The first run may
download PostgreSQL and the Testcontainers cleanup image.

Use the installed Docker engine directly; no Docker API-version override is
required. If Docker Desktop was reinstalled to a different directory, restart
your IDE and terminal to refresh PATH before using the `docker` command directly.
Unit tests and market endpoint tests can run without Docker:

```powershell
dotnet test backend.Test/backend.Test.csproj --filter "FullyQualifiedName~backend.Test.Unit|FullyQualifiedName~Features.Markets"
```

`backend.Test/TestDoubles/ApiWebApplicationFactory.cs` provides the shared test
host configuration. It replaces the development connection with the provided
test connection, registers Npgsql and the real seeding hooks, uses Development
for OpenAPI checks, and logs to the console
without requiring Windows Event Log access. `CreateApiClient(factory)` supplies
the common HTTPS base address and disables redirects.

`PostgreSqlFixture` uses xUnit's class-fixture lifecycle to start one container
for each test class that uses it. Its `CreateFactoryAsync` creates a uniquely named
database for each factory and applies the actual EF migrations and content
seeding. Databases disappear when the fixture disposes the container.

Endpoint test classes use xUnit's per-test lifecycle for every test case,
including each theory data row. Learning tests implement `IAsyncLifetime`:
`InitializeAsync` creates a fresh factory, migrates/seeds its database and clears
the lessons. The glossary read test uses the seeded terms, while the empty glossary
test clears them in its own database.
`SeedLessonsAsync` saves each test's data in a short-lived scope, and
`DisposeAsync` cleans up the client and factory. Market tests use `IDisposable`
for cleanup and configure their provider handler before sending requests.
The factory accepts an optional service-configuration callback for such feature
overrides. Market tests do not need to create database tables.
Tests without database access omit the connection string; attempting to resolve
`AppDbContext` then fails explicitly instead of connecting to development.
`Integration/Infrastructure/Persistence/PostgreSqlFixtureTests.cs` verifies
database isolation. `LearningSeederTests.cs` in the same folder verifies that
repeated migration/seeding preserves all six lessons and 25 glossary entries,
including their IDs and curriculum order. Both query `AppDbContext` directly;
HTTP behavior stays in the feature endpoint tests. No SQLite dependency
or `EnsureCreatedAsync` schema creation is used in tests.

### Glossary reads (CG-013)

Run the public `GET /api/learning/glossary` in [Learning.http](../docs/api/Learning.http)
without a request body or login. Expect HTTP 200 with a `data` array of 25 seeded
terms ordered alphabetically from Altcoin to Wallet. Each entry contains `id`,
`term` and `definition`. An empty glossary returns HTTP 200 with `{"data":[]}`.

### Lesson reads (CG-012)

`GET /api/learning/lessons` is public and returns `{"data":[...]}` with lesson
summaries containing `id`, `slug`, `title` and `sortOrder`. Full Markdown content
is excluded. Results are ordered by `SortOrder`, then `Id`; an empty database
returns HTTP 200 with `{"data":[]}`.

`GET /api/learning/lessons/{slug}` is also public and returns a single `LessonDto`
under `data`, with the same summary fields plus the full Markdown `content`.
Slugs are matched exactly and case-sensitively against the stored lowercase
values; no trimming or normalization is performed. Unknown slugs, partial
matches and different casing return HTTP 404 Problem Details with the title
"Lesson not found.".

`Features/Learning/LearningController.cs` inherits the same base controller as
markets and delegates to the scoped `LearningService`. The service queries
`AppDbContext` without tracking, projects directly into `LessonSummaryDto` or
`LessonDto`, and passes request cancellation to EF Core. Detail lookup uses the
unique slug and returns null when no row matches; the controller translates
that result into 404. There is no new repository layer or request validator.

`backend.Test/Integration/Features/Learning/LearningEndpointTests.cs` follows the
existing test-host structure and uses isolated PostgreSQL databases to verify public
access, summary fields, ordering including tied sort orders, and empty results.
They also check full detail responses, unchanged Markdown, missing/nonmatching
slugs returning Problem Details, and OpenAPI routes and the slug parameter.
They now execute real PostgreSQL migrations and seeding and do not modify the
development PostgreSQL database.

For manual verification, start the seeded PostgreSQL database and API, then send
the requests in [Learning.http](../docs/api/Learning.http) or use Swagger/Postman.
Expect HTTP 200 and six summaries ordered from `what-is-crypto` to
`risks-and-scams`, with no `content` field. Fetch `/api/learning/lessons/blockchain`
and expect HTTP 200 with the Blockchain lesson including Markdown `content`.
Fetch `/api/learning/lessons/unknown-lesson` and expect HTTP 404 Problem Details
with the title "Lesson not found.". The developer confirmed the list returns
six ordered items. The coding agent also verified list, detail and unknown-slug
responses against the recreated development database after migration/seeding,
and confirmed repeated startup preserves all six lesson IDs.

### Quiz API (CG-014)

`GET /api/learning/quizzes/crypto-basics` is public and returns the seeded quiz's
ID, slug, title and ordered questions/options under `data`. Correct answers and
explanations are excluded from this response. Unknown slugs return 404.

`POST /api/learning/quizzes/{quizId}/submissions` accepts an `answers` array of
`{ "questionId": 1, "selectedOptionId": 2 }` objects. Use actual IDs from the GET
response. Supply exactly one answer per question, in any order. Missing, null,
duplicate or unknown answers and options from another question return 400
Validation Problem Details. Unknown quizzes return 404. Malformed JSON and
unrecognized properties, including client-supplied scores, are rejected with 400.
Quiz answer validation uses the title `Please check your quiz answers.` and
readable keys such as `Question 2`. Messages include the question text and how
to correct the submission. General submission errors use the `Quiz` key.
These question labels follow `SortOrder`, regardless of the submitted answer order.

The response contains `data.quizId`, `correctAnswers`, `totalQuestions` and
ordered `answers` feedback. Each feedback item includes the question ID, selected
and correct option IDs, correctness and the educational explanation. The score
is a count out of the total (for example 4 out of 5). Guests can submit repeatedly;
only signed-in submissions save completion. Individual attempts remain transient.

The existing Learning controller/service handles routes and EF queries.
`SubmitQuiz/SubmitQuizRequestValidator` validates against the loaded quiz, so the
controller creates it per submission. `QuizGrader` is a small pure helper that
grades validated answers using the database answer key. No repository is added.
Quiz reads, submission reads and seeding explicitly use a single EF query for
the small question/option graph.

Use [Learning.http](../docs/api/Learning.http) for manual checks. Automated tests
cover grading, validation, PostgreSQL endpoint responses, answer-key exclusion,
malformed JSON, score tampering and OpenAPI routes.

### Learning progress (CG-018)

Apply the AddLearningProgress migration using [the PostgreSQL guide](../docs/Local_PostgreSQL.md).
With cookies enabled, follow [Learning.http](../docs/api/Learning.http). GET requests
and the lesson PUT have no body. Refresh the antiforgery token after each login.

- `GET /api/me/progress` returns 200 with `data.completedLessonIds` and
  `data.completedQuizIds` in ascending ID order. A new account has two empty arrays.
- `PUT /api/me/progress/lessons/{lessonId}` returns 204 on first and repeated
  completion or 404 for an unknown lesson. Both progress endpoints require login (401).
- Signed-in lesson writes and quiz submissions require the antiforgery cookie
  and request header (400 if missing). A graded submission counts even at zero
  correct. Invalid answers never create a completion. Guest quizzes remain public.
- PostgreSQL keeps the first UTC timestamp per account and item. Identity supplies
  the owner. Deleting the account or content cascades to its completion rows.

### Virtual trades (CG-025)

Run `docker compose up -d postgres` and
`dotnet run --project backend/backend.csproj --launch-profile http` from the repository root.
Import [Portfolio.postman_collection.json](../docs/api/Portfolio.postman_collection.json)
into Postman. Use a fresh cookie jar for localhost, keep cookies enabled and run
the collection in order once. The collection variable `baseUrl` defaults to
`http://localhost:5123`. No separate environment is needed. Each run creates two
local test accounts and leaves their virtual history in the database. Quote
cache misses use the configured CoinMarketCap provider and require internet access.

The collection registers and signs in both accounts in sequence. It refreshes
the antiforgery token after each login. Expect 42 requests and 84 passing assertions,
including intentional HTTP errors. The owner buys 0.5 and 0.3 BTC, sells 0.2,
fails to sell 0.7, sells the remaining 0.6, then buys 0.1. The second account
cannot sell that 0.1 BTC. If quotes fail, check provider availability before
repeating the run. Each accepted POST records a new simulated trade.

For individual checks, sign in with cookies, then send
`GET /api/auth/antiforgery` with no body. Send `data.requestToken` in the
`RequestVerificationToken` header with `POST /api/portfolio/transactions`
and `Content-Type: application/json`.

```json
{ "cmcCoinId": 1, "side": "BUY", "quantity": 0.5 }
```

Expect 201 with `data` containing the transaction ID, coin ID, side, quantity,
server reference price in USD, total in USD and UTC trade time. To sell half,
send the same POST with this body and expect 201.

```json
{ "cmcCoinId": 1, "side": "SELL", "quantity": 0.25 }
```

The [browser form](../frontend/README.md#simulated-trades-cg-028) sends quantity
as decimal text to preserve all digits when the server binds the value to a
decimal. Numeric JSON quantities are also supported.

Only BUY and SELL are valid. Quantities must be positive with at most 12 integer
and 16 fractional digits. Malformed JSON, extra properties, invalid inputs or
a missing antiforgery token return 400. Guests receive 401. Unknown coins
return 404 and insufficient holdings return 409. An unusable quote or provider
failure returns 503, including Retry-After when supplied for rate limiting.
Timeouts return 504. Failed trades do not create a portfolio or transaction.

The first successful BUY creates the owner's USD portfolio. The service gets
the quote before locking the portfolio row. A separate balance query after
acquiring the lock includes trades committed by earlier writers. To verify
concurrent first buys and conflicting sells with PostgreSQL and fake quotes,
run `dotnet test backend.Test --filter FullyQualifiedName~TradeEndpointTests`.

### Portfolio holdings (CG-026)

Restart the API with the updated code. Import the updated Portfolio collection
from the [virtual trades instructions](#virtual-trades-cg-025) and run it in order.
The new requests call `GET /api/portfolio` with the login cookie and no body.
Guests receive 401. A signed-in account without open positions receives 200,
an empty `data.holdings` array and `data.totalValueUsd` of zero. Reading the
portfolio does not create one.

Inspect the owner's BTC quantity after each trade. Expect 0.5, 0.8, 0.6,
still 0.6 after the rejected sale, then an empty list and finally 0.1.
The second user should see an empty list. Postman checks the weighted average
against the prices recorded on the BUY responses. A partial sale keeps that
average. Buying after selling everything starts a new average.

For each open position, `currentValueUsd` is quantity times the current USD
price. `unrealizedPnlPercent` is the difference between current and average
price divided by average price, multiplied by 100. A cached quote can give
0% throughout a quick run. Check `quoteTimestampUtc` for the provider's
update time. To observe a change, pause before logout and resend the GET
after a new quote becomes available.

Missing quotes leave coin ID, quantity and average price intact. The holding
uses its saved name and symbol when available. Current price, quote time,
value and P/L are null for the affected holding.
The API returns 200 with `isValuationComplete: false` and `totalValueUsd: null`
while other holdings retain their valuations. To exercise missing quotes and
price changes without waiting for the market, run
`dotnet test backend.Test -c Release --filter FullyQualifiedName~Portfolio`.

### Portfolio transaction history (CG-027)

With the login cookie, send `GET /api/portfolio/transactions?page=1&limit=10`
with no body. A 200 response contains `data.items`, `page`, `limit` and `hasNext`
inside the data envelope. Trades include closed positions and use the recorded
price and UTC timestamp. The server saves `coinName` and `coinSymbol` from the
trade quote so history can display both after a full sale. Older trades without
known labels can return null. Trades are ordered by timestamp descending, then ID
descending. No provider request is made. An empty page returns an empty list.
Guests receive 401. Page numbers start at 1 and limits range from 1 to 50.
Invalid values and offsets above the supported integer range return 400.
See the [dashboard checks](../frontend/README.md#portfolio-dashboard-cg-027).

### Watchlist API (CG-020)

Use [Watchlists.http](../docs/api/Watchlists.http) with a cookie jar and named
request support. GET and DELETE have no body. Authenticate with the Identity
cookie and send a fresh signed-in antiforgery token on POST and DELETE.

| Request | Successful response |
|---|---|
| `GET /api/watchlists` | 200 with a data array containing the owner's default list, its ID, name, isDefault, coinIds in insertion order and coinLimit (10). |
| `POST /api/watchlists/{id}/coins` with `{"cmcCoinId":1}` | 201 with data.cmcCoinId and a Location header. |
| `DELETE /api/watchlists/{id}/coins/{coinId}` | 204 with no body. Use the CMC coin ID. |

Guests receive 401. Invalid IDs, invalid JSON and missing antiforgery tokens
return 400. Missing or inaccessible lists, unknown coins and missing items
return 404. Duplicate and full-list additions return distinct 409 problems.
Coin verification failures return 503 (including provider rate limits) or
504 for timeouts. Reads and deletes work without market access.

The initial ownership, duplicate and limit checks avoid unnecessary provider
calls. After verification, the API locks the owned default list with
`FOR UPDATE` and rechecks the count and duplicate in a separate statement at
Read Committed isolation. All future additions must follow the same locking
protocol. Test with Docker running using
`dotnet test backend.Test --filter FullyQualifiedName~WatchlistEndpointTests`.
The tests synchronize two additions after the initial checks and use a fake
market provider. Manual valid additions use the configured market provider.

### Default watchlists (CG-019)

Restart the Development API to apply `AddDefaultWatchlists` with the default
startup settings. For explicit migration commands and how to open psql, see
[Local PostgreSQL](../docs/Local_PostgreSQL.md). The migration creates one
empty **My Watchlist** for each existing account. For new registrations,
Identity saves the user and its default watchlist together in one EF transaction.
Deleting a user cascades to their lists and items.

1. Register two disposable accounts via the account form or steps 2 and 3 of
   [Auth.http](../docs/api/Auth.http) with separate email addresses. Expect 201
   each time. Repeating an email should return 400.
2. In your local development database, run the query below. Check both new
   accounts and an older one if available. Each should have one row with a
   distinct list ID and the name **My Watchlist**. A null ID means a missing list.
   Restart the API and check that the IDs stay the same.

```sql
SELECT u."Email", w."Id", w."Name"
FROM "AspNetUsers" u
LEFT JOIN "Watchlists" w ON w."UserId" = u."Id" AND w."IsDefault"
ORDER BY u."Email";
```

3. Optional duplicate checks in psql. Replace the email with a newly registered
   test account. Run the entire block in one session. Expect zero inserted
   defaults, then one inserted coin, then zero duplicate coins. Rollback
   discards the test rows.

```sql
BEGIN;
INSERT INTO "Watchlists" ("UserId", "Name", "IsDefault")
SELECT "Id", 'Duplicate', TRUE FROM "AspNetUsers" WHERE "Email" = 'test@example.test'
ON CONFLICT ("UserId") WHERE "IsDefault" DO NOTHING;

INSERT INTO "WatchlistItems" ("WatchlistId", "CmcCoinId")
SELECT w."Id", 1 FROM "Watchlists" w JOIN "AspNetUsers" u ON u."Id" = w."UserId"
WHERE u."Email" = 'test@example.test' AND w."IsDefault"
ON CONFLICT ("WatchlistId", "CmcCoinId") DO NOTHING;

INSERT INTO "WatchlistItems" ("WatchlistId", "CmcCoinId")
SELECT w."Id", 1 FROM "Watchlists" w JOIN "AspNetUsers" u ON u."Id" = w."UserId"
WHERE u."Email" = 'test@example.test' AND w."IsDefault"
ON CONFLICT ("WatchlistId", "CmcCoinId") DO NOTHING;
ROLLBACK;
```

4. To check owner isolation, run `dotnet test backend.Test --filter FullyQualifiedName~Watchlist`
   from the repository root with Docker running. The tests use isolated databases.
   The service derives the owner from the signed-in identity. HTTP coin operations
   and the watchlist screen belong to CG-020 and CG-021.

### Account authentication (CG-016)

Start the Development API with PostgreSQL as described above. Restart any
older API process to load this build. Development startup applies
`AddAccountIdentity` to the configured database. The test suite uses separate
PostgreSQL databases.

Open [Auth.http](../docs/api/Auth.http) with a client that supports named
requests and a cookie jar. Run it in order on one host. Use a disposable
test email and password. Never save a real password in the repo.

| Request | Expected result |
|---|---|
| GET /api/auth/antiforgery | 200 with a header name and request token. Keep the matching cookie. |
| POST /api/auth/register | 201 with no body. Invalid email, weak password or duplicate account returns 400. Registration leaves you signed out. |
| POST /api/auth/login | 204 with the Identity cookie. Unknown account and wrong password both return 401. |
| GET /api/me | 200 with only `data.id` and `data.email` when signed in. Guests receive 401. |
| POST /api/auth/logout | 204 clears the cookie. The next profile request returns 401. |

GET requests have no body. Send the token in the returned header on every
auth POST. Refresh the token after login and logout because the user changed.
Omitting the header or reusing the guest token for logout returns 400.
The anonymous quiz submission endpoint keeps its existing behavior.

Identity hashes passwords and uses its default password and lockout policies.
We use email as the username. The account ID stays the same across logins.
Restart the API and sign in again to check that the database preserved the account.

Inspect the application cookie in the login response. With `rememberMe`
omitted or false it has no Expires attribute. With true it has a fixed expiry.
Both tickets expire on the server after `Authentication:CookieLifetimeDays`
from appsettings.json (default 7, allowed 7–14). Set
`Authentication__CookieLifetimeDays` to override it before startup.
The application cookie is HttpOnly and SameSite=Lax. It requires HTTPS
outside Development. Local Development follows the request scheme.
Closing a tab is not a logout. Browsers can restore session cookies.

### Code organization

`Features/Markets` groups application code by market use case:

| Location | Responsibility |
|---|---|
| `MarketController.cs` | Incoming HTTP requests and responses |
| `MarketService.cs` | Fetching, mapping and filtering workflow |
| `GetCoins/` | Listing request and pagination validator |
| `GetCoinById/` | Single-coin request and ID validator |
| `Contracts/` | Application response DTOs |
| `Mapping/` | Provider-to-DTO conversion |
| `Exceptions/` | Market-provider failure types |

The shared `Controllers/BaseApiController.cs` supplies API conventions.
`ExceptionHandling/GlobalExceptionHandler.cs` converts uncaught exceptions into
HTTP responses. Provider HTTP clients and their JSON models live under
`Infrastructure/ExternalApis/CoinMarketCap`; they are separate from API DTOs.
Namespaces follow the folders, including the provider client namespace.

The test project keeps isolated class tests under `backend.Test/Unit`, HTTP
test-host checks under `backend.Test/Integration`, and shared fake/slow HTTP
handlers under `backend.Test/TestDoubles/Http`. Feature and infrastructure test
folders mirror their backend counterparts. The endpoint test's private
unexpected-failure handler stays nested because only that test class uses it.

Manual requests are grouped in `docs/api` at the repository root:
[Market.http](../docs/api/Market.http) and the optional
[Postman collection](../docs/api/CryptoGuide.postman_collection.json).

### Market sentiment (CG-022)

Public `GET http://localhost:5123/api/market/sentiment` takes no body or parameters.
The [Alternative.me Fear & Greed API](https://alternative.me/crypto/fear-and-greed-index/#api)
returns the latest reading by default at `GET https://api.alternative.me/fng/`. No key is required.
The timestamp is the provider's Unix time converted to UTC. The dashboard (CG-023)
must display **Source: Alternative.me** next to the reading and explain missing data.

`AlternativeMeClient` checks the response structure and throws the same provider
exceptions as `CoinMarketCapClient`. `SentimentMapper` validates the score, label and
timestamp, preserving a score of zero. `SentimentService` handles unusable readings and exceptions.
`ProviderCache` caches valid readings for one hour and applies Alternative.me's
cooldown independently of CoinMarketCap. Caller cancellation propagates. A timeout (five seconds),
network or HTTP failure, provider error or unusable reading returns HTTP 200 with
`{"data":{"isAvailable":false,"score":null,"classification":null,"timestamp":null}}`.
The next request can try again. HTTP 429 pauses outbound requests for the supplied
`Retry-After` interval or one minute if absent. There are no automatic retries.

#### Manual checks

1. Start the API with `make up`. Import [Sentiment.postman_collection.json](../docs/api/Sentiment.postman_collection.json)
   and run the collection in order with `expectedAvailable` set to `true`.
   Both requests should return HTTP 200 with the same integer score (0–100), classification
   and UTC timestamp. On a fresh API process check the server logs for one outbound GET.
2. Stop the API. In a **new PowerShell window** at the repository root, simulate
   an unreachable provider for this process by pointing HTTPS at an unused local port.

   ```powershell
   $env:HTTPS_PROXY = "http://127.0.0.1:1"
   $env:NO_PROXY = "localhost,127.0.0.1"
   dotnet run --project backend/backend.csproj --launch-profile http -- --Database:ApplyMigrationsOnStartup=false
   ```

3. Set the collection variable `expectedAvailable` to `false` and rerun. Check the
   unavailable response above. Stop the API and close that shell to discard the proxy settings.
   Restart normally, reset the variable to `true` and rerun to check recovery.

### Market caching (CG-037)

`MarketService` and `SentimentService` use the same [ProviderCache](Infrastructure/Caching/ProviderCache.cs).
`AddMemoryCache()` supplies the shared in-memory store. `AddSingleton<ProviderCache>()`
registers the code that reads and writes that store. Both feature services are scoped
to the current request. Entries and cooldowns are isolated by provider.

CoinMarketCap listings use page and limit as the key. Individual quotes use the coin ID.
Each fresh listing also populates the detail cache for every valid coin it contains,
with the same expiration. An older quote cannot replace a newer detail or extend
its lifetime. Opening a listed coin works during a rate-limit cooldown until its
entry expires. A coin missing from the cache still needs a provider request.
The watchlist uses those same routes. Account data stays separate. Identical concurrent
misses share one fetch. No background job runs. Reading a value never extends its lifetime.
The next request after freshness expires attempts a refresh subject to provider
limits. Restarting the API clears both providers' caches.

Only valid mapped coins with positive IDs enter the cache. Empty results, missing
coins and errors are never cached. The API preserves `lastUpdatedUtc` from the
provider. The browser's retrieval time describes the API response, not the age
of the source data. The `ProviderCache` section in `appsettings.json` uses hours, minutes
and seconds. CoinMarketCap uses `00:05:00`, AlternativeMe uses `01:00:00` and the
fallback cooldown uses `00:01:00`. A valid provider `Retry-After` takes precedence.

#### Check market caching

In Postman, open the response **Headers** tab. Both market quotes and sentiment
include `X-Cache: MISS` for newly fetched data (including simultaneous requests
sharing that fetch) or `X-Cache: HIT` for an existing entry. `X-Cache-Expires-In`
is the remaining fresh lifetime in seconds rounded up. Display requests can
also receive [STALE](#stale-market-display-cg-0392). Hits do not reset it. Errors,
empty results and unavailable sentiment omit both headers. The JSON is unchanged.

1. Stop the running `make up` with Ctrl+C. Run `make up` again from the repository
   root. Before opening the UI, reimport the updated collections. Run
   [MarketCache.postman_collection.json](../docs/api/MarketCache.postman_collection.json)
   in order. The six public GET requests need no body, sign-in or key.
2. With the provider available, leave `expectedStatus` at `200`. Expect four
   200 responses and two 400 responses. The collection requests the dashboard listing
   and uses its first coin ID for both detail checks. On a fresh API the first
   four should show MISS, HIT, HIT, HIT with just one outbound CoinMarketCap request.
   Repeat after ten seconds. Expect four hits with about
   290 seconds remaining. The two invalid requests have no cache headers.
3. After five minutes from the initial requests, run the collection again.
   Expect a listing MISS with 300 seconds remaining and a HIT for its first coin.
   A provider outage gives 502, a timeout
   gives 504 and a rate limit gives 503, with no expired quotes returned.
4. If the first outbound request returns 429 on a fresh process, set the collection
   variable `expectedStatus` to `503` and rerun during the cooldown. The four valid
   requests return 503, invalid inputs still return 400, and no new provider call
   occurs. Reset the variable to `200` after the cooldown. A cached hit can still
   succeed if the limit was reached after some quotes were loaded.
5. To check 429 and expiry without exhausting the public quota, run
   `dotnet test backend.Test/backend.Test.csproj -c Release --filter "FullyQualifiedName~MarketEndpointTests|FullyQualifiedName~SentimentEndpointTests|FullyQualifiedName~ProviderCacheTests"`.
   The endpoint suites use a fake clock and simulated providers. `ProviderCacheTests`
   checks shared cache behavior in isolation.
6. To verify isolation, run the [sentiment collection](../docs/api/Sentiment.postman_collection.json)
   before and after the five-minute quote expiry. With Alternative.me available,
   expect an initial MISS with 3600 seconds remaining, then HIT until the hour expires. If CoinMarketCap is
   rate limited, a fresh sentiment request should still work.

### Market integration (CG-005)

With the API running, send `GET http://localhost:5123/api/market/coins`.
This endpoint requests the top 50 coins in USD from
CoinMarketCap's [authenticated API](https://coinmarketcap.com/api/documentation/pro-api-reference/cryptocurrency).
The backend sends the key in the `X-CMC_PRO_API_KEY` header for
`/v3/cryptocurrency/listings/latest` and `/v3/cryptocurrency/quotes/latest`.
Cache misses require internet access and consume account quota.
To check both operations after a restart, request `/api/market/coins/1` first,
then `/api/market/coins`. Expect 200 and `X-Cache: MISS` for both. Repeat
the first request within five minutes and expect `X-Cache: HIT`.

The response contains a `data` array of application-owned `CoinDto` objects,
mapped from provider models. Pagination and fetching a single coin by ID are
supported.

### Controller and service separation

`MarketController` in `Features/Markets` handles HTTP and returns the existing
`{"data":[...]}` response. It inherits `[ApiController]` and
`[Route("api/[controller]")]` from the shared abstract `BaseApiController`.
The route token uses the concrete class name without the `Controller` suffix,
Actions each declare one `[HttpGet]` route: `coins` for the list and
`coins/{id:int}` for details. Combined with the inherited controller prefix,
the endpoints are `/api/market/coins` and `/api/market/coins/{id}`.
ASP.NET Core route matching is case-insensitive. Renaming a controller changes
its inherited route prefix.

`MarketService` fetches provider listings, maps them into DTOs,
and filters incomplete coins. The controller receives the concrete service
through constructor injection. `CoinMarketCapClient` owns outgoing HTTP requests
and deserialization. The global exception handler still maps failures to
Problem Details responses.

`Program.cs` registers controllers using `AddControllers`, registers the scoped
market service, and maps controller routes using `MapControllers`. The request
flow is controller -> service -> provider client -> CoinMarketCap, with the
existing cancellation token passed through each layer. FluentValidation checks
pagination and coin-ID requests before the service is called. The backlog is
unchanged. Routes currently follow the inherited `/api/[controller]` convention.

### Pagination and validation (CG-007)

`GET /api/market/coins?page=2&limit=10` requests the second page of ten provider records.
Omitted parameters default to page 1 and limit 50. `Page` must be positive and
`Limit` must be between 1 and 50. The provider offset is calculated as
`start = (page - 1) * limit + 1`, so page 2 with limit 10 sends start 11.

`GetMarketCoinsRequestValidator` is registered as a concrete scoped service and
called explicitly using `ValidateAsync` in the controller. Invalid requests
return HTTP 400 Problem Details with errors grouped by property, without calling
the provider. Nonnumeric query values are rejected by ASP.NET Core model binding.

The validator uses `long` arithmetic to reject page/limit combinations whose
calculated start exceeds `int.MaxValue`. These are numeric safety limits, not
a guarantee that the provider contains records for every accepted page.
Incomplete coins are filtered within the requested provider page; the API does
not fetch extra pages to replace them, so fewer than `limit` coins may be returned.

Tests cover validator rules, query defaults, pagination forwarding, overflow
boundaries and rejection before any outbound request. Tests use fake responses.

### Single coin by ID

`GET /api/market/coins/1` returns one mapped coin under `data`, using its CMC ID rather
than its market rank. IDs identify coins; market ranks may change. The controller
binds `GetMarketCoinRequest` from the route and explicitly runs its validator.
Zero and negative IDs return HTTP 400 with an `Id` validation error before any
provider call. The `int` route constraint excludes noninteger paths.

The service calls the client's `/v3/cryptocurrency/quotes/latest` integration
with `id`, `convert=USD` and `skip_invalid=true`. The existing response models
and mapper are reused. A successful provider response with no matching ID
returns HTTP 404. An existing coin missing required quote fields returns 502,
since unavailable data does not establish that the coin does not exist.
Provider rate limits return 503; other HTTP/JSON failures return 502 and timeouts
return 504.

Focused endpoint tests cover ID versus rank, zero/negative IDs, an absent coin
and a provider failure, using fake responses rather than live API calls.

### CG-007 acceptance verification

The automated suite verifies listing responses, query defaults, pagination
boundaries, invalid requests making no provider call, detail lookup by ID,
404 for an empty successful lookup, 502 for provider failures or incomplete
detail data, and OpenAPI discovery of both backlog routes and their parameters.
The service's incomplete-data error has no artificial inner JSON parsing error;
HTTP and actual JSON exceptions are still preserved by the provider client.

Swagger UI is available at `/swagger` and its OpenAPI document at
`/openapi/v1.json` in Development. Import
[`docs/api/CryptoGuide.postman_collection.json`](../docs/api/CryptoGuide.postman_collection.json)
into Postman and run it against the current API for the explicit manual
acceptance check. The collection includes success, invalid page, invalid ID
and unknown-ID cases. Successful reads and the unknown-ID check call the live
provider; provider rate limits or outages can produce 502/503/504 instead of the expected
success or not-found statuses. Unknown-ID behavior relies on the provider's
`skip_invalid=true` handling and should be confirmed in this live check.

Postman execution has not been performed by the coding agent. Automated
verification does not constitute recorded manual Postman evidence; this final
acceptance step remains for the developer before marking CG-007 Done.

### CoinMarketCap timeouts and retries (CG-038)

The backend retries only the CoinMarketCap listings and individual quote GETs.
All readers sharing a cache miss share one retry sequence. A browser request
can therefore recover from a brief outage without a second click. No work is
scheduled after the request finishes.

The `CoinMarketCap` section of `appsettings.json` controls the limits.

| Setting | Default | Meaning |
|---|---|---|
| `TotalTimeout` | 10 seconds | Maximum time for all attempts and waits combined, capped at 10 seconds |
| `AttemptTimeout` | 3 seconds | Per HTTP request, at most the total timeout |
| `MaxRetries` | 2 | Zero to two retries after the first request |
| `InitialBackoff` | 250 ms | Doubles for the second retry, with ±20% jitter on each delay |

Durations must be positive and the initial backoff must be below the total
timeout. Invalid settings fail startup. Keep the API key outside source control.
Transient connection failures, attempt timeouts and HTTP 408, 500, 502, 503
and 504 permit another attempt. Ordinary 4xx responses, malformed successful
payloads and missing coins do not. Caller cancellation interrupts requests and waits.
The client wraps HTTP/network and JSON failures in `MarketDataProviderException`,
and timeouts in `MarketDataProviderTimeoutException`, preserving the original
exception as `InnerException`. Caller cancellation is not wrapped as a timeout.

The global exception handler writes Problem Details JSON with these statuses:

| Failure | HTTP status |
|---|---|
| Provider rate limit (HTTP 429) | 503 Service Unavailable |
| Provider HTTP/network failure or malformed JSON | 502 Bad Gateway |
| Provider timeout | 504 Gateway Timeout |
| Unexpected application exception | 500 Internal Server Error |

Unrecovered provider 429 responses become
`MarketDataProviderRateLimitException`. The global handler logs the upstream
429 and returns the fixed title "Market data is temporarily unavailable. Please
try again later." for both listing and detail endpoints. The raw provider error
body is not returned. A valid provider `Retry-After` header (seconds or an HTTP
date) is forwarded. If absent or invalid, the original 503 omits the header and
the API pauses calls for 60 seconds. During cooldown valid hits still succeed.
Misses return 503 with the remaining wait in seconds. The original request
can retry after a valid short wait if it fits the remaining budget. It waits
for at least the backoff and the shared cooldown, then checks the cooldown
again before sending. CoinMarketCap daily and monthly exhaustion codes 1009
and 1010 stop the retry sequence. A 60-second cooldown always requires a new
request after expiry. Valid cached quotes remain available in the meantime.

Responses use fixed titles and do not expose exception messages or stack traces.
Client tests and market endpoint integration tests use fake HTTP handlers;
they do not call CoinMarketCap or consume its quota. They cover successful
deserialization, HTTP failure, malformed JSON and timeout. Endpoint tests also
check the generic 500 fallback and Problem Details responses.

#### Verify recovery locally without provider traffic

Run the following from the repository root or debug the named tests in the IDE.

```powershell
dotnet test backend.Test/backend.Test.csproj -c Release --filter "FullyQualifiedName~CoinMarketCapClientTests|FullyQualifiedName~MarketEndpointTests"
```

1. In `RecoveredListingIsAuthenticatedOnEveryAttemptAndPopulatesDetails`,
   inspect `handler.Calls` after the listing succeeds. Expect three calls
   (connection failure, 503, success) and a detail HIT with no fourth call.
2. In `ShortCooldownBlocksOtherMissesThenAllowsRecovery`, step over the two
   simulated one-second advances. The detail miss is blocked at one second.
   The listing succeeds on its second call at two seconds. Compare with
   `CooldownBlocksMissesAcrossEndpointsButAllowsHits` for the 60-second fallback.
3. Check `PermanentErrorsAndMalformedJsonAreNeverRetried` for one call on 401.
   In `GetMarket_Returns504WhenProviderTimesOut`, expect three timed-out
   attempts and a single 504. The endpoint test shortens attempt and backoff
   settings. `TotalDeadlineIncludesEarlierAttemptsAndWaits` uses simulated
   time to show the deadline can stop retries earlier.

### Verify independent features during an outage (CG-039.4)

Start Docker and run this from the repository root. The test uses an isolated
PostgreSQL database, a generated test login, a fake clock and a simulated
CoinMarketCap handler. No provider credentials or running API are needed.

```powershell
dotnet test backend.Test/backend.Test.csproj -c Release --filter FullyQualifiedName~MarketOutageTests
```

For manual inspection, debug [MarketOutageTests](../backend.Test/Integration/Features/Portfolio/MarketOutageTests.cs)
in your .NET test explorer. Step through these checkpoints on the same host.

1. Break at `clock.Advance(300)`. Inspect `purchase` and the preceding
   `CheckPosition` call. Two simulated units bought at $2 are worth $4.
2. Step through the three failed operations. The fake provider returns 503,
   the API reports 502 after retries, then the open circuit rejects a new ID
   with 503 and a 30-second Retry-After. Record `callsAtBreak`.
3. Before login, inspect the lesson list and the selected lesson's content.
   The fresh client gets 401 for transaction history. Login returns 204,
   `/api/me` identifies the owner and history returns the original purchase.
4. Step into `CheckPosition(visitor, null)`. Inspect the JSON returned by
   `GET /api/portfolio`. Quantity and average remain 2. Current price, quote
   time, holding value and total are null. The valuation is incomplete.
   Confirm `provider.Calls` still equals `callsAtBreak`.
5. Advance the clock by 30 seconds and restore the handler. Inspect the
   final portfolio response for a fresh timestamp and the $4 total.
   Exactly one new provider call occurs and the purchase is unchanged.

See the [browser walkthrough](../frontend/README.md#portfolio-outage-and-recovery-cg-0394)
for the corresponding display checks.

### CoinMarketCap circuit breaker (CG-039.1)

Listings and quotes share one circuit per API process. The `CoinMarketCap`
settings `CircuitFailureThreshold` (3) and `CircuitBreakDuration` (00:00:30)
must both be positive. The breaker counts each shared fetch once after retries.
HTTP 5xx, HTTP 408, provider timeouts and transient connection failures count.
A successful provider response resets the count. Caller cancellation, malformed
JSON and other 4xx responses leave it unchanged. HTTP 429 keeps its own cooldown.

The request that opens the circuit still returns its original 502 or 504.
During the break, fresh cache hits work and new misses return 503 with
`Retry-After` in seconds. Scheduled retries check the circuit before sending.
After the break, the first miss gets one recovery operation with the usual
retry budget. Other misses receive 503 with a one-second retry hint while
the probe runs. Success closes the circuit. A counted failure starts another
break. Cancellation or an inconclusive result frees the slot for the next miss.
There is no background polling. Display requests can opt into fallback as described below.

To reproduce locally, use the focused test command above or step through these
tests in a debugger. Both use simulated time and fake provider responses.

1. In `OpenCircuitBlocksOnlyMarketMissesUntilRecovery`, inspect the provider
   count after one successful listing and three failed pages. It stays at 10
   while an uncached detail returns 503 with 23 seconds remaining, a cached
   detail returns HIT and sentiment succeeds. Advance the last 23 seconds.
   The recovered detail and a new listing bring the count to 12.
2. In `SuccessResetsTimeoutCountAndFailedProbeRestartsBreak`, observe a success
   clearing two timeouts. Three new timeouts open the circuit. A failed probe
   blocks requests for another 30 seconds before a successful probe.

### Stale market display (CG-039.2)

Only these public GETs support display fallback. Omit `allowStale` or set it
to `false` for the default fresh-only behavior.

- `GET /api/market/coins?page=1&limit=50&allowStale=true`
- `GET /api/market/coins/1?allowStale=true`

Each validated page and coin stays fresh for five minutes by default.
`ProviderCache:CoinMarketCapStaleWindow` adds `00:10:00` of in-process
retention after freshness ends. Set it to `00:00:00` to disable fallback.
The deadlines start with the successful fetch. A listing seeds its coins
with the same deadlines. Reading retained data never renews them.
Eviction or restart may remove data sooner. This local learning setup
uses an operational cache only. Check the applicable
[CoinMarketCap licence](https://coinmarketcap.com/legal/pro-api-terms-personal/)
before sharing data or deploying publicly.

The API tries the normal refresh first. After exhausted 5xx, HTTP 408,
transient connection errors, provider timeouts, rate limits, cooldowns or
an open circuit, a matching retained value can return **200** with
`X-Cache: STALE`, `X-Cache-Expires-In: 0` and unchanged `data` and
`lastUpdatedUtc`. Match pages by page and limit and details by ID.
A missing or expired entry preserves the original 502, 503 (including
applicable Retry-After) or 504. Caller cancellation, authentication errors,
invalid responses and missing coins never trigger fallback. Sentiment
keeps its independent one-hour cache. A successful refresh replaces stale
data and restores normal MISS/HIT headers.

The frontend opts in with [visible warnings and retry](../frontend/README.md#stale-market-prices-cg-0393). Trades,
watchlist additions and portfolio valuations always use fresh-only reads.
Two callers may share a failed refresh while receiving different results.

#### Reproduce an outage without provider credentials

Run from the repository root with Docker running. These tests use fake
handlers, controlled expiry and isolated PostgreSQL for account operations.

```powershell
dotnet test backend.Test/backend.Test.csproj -c Release --filter "FullyQualifiedName~Retained|FullyQualifiedName~Stale|FullyQualifiedName~SharedRefresh"
```

1. Step through `RetainedListingAndDetailsRespectCooldownKeysAndAbsoluteDeadlines`.
   Inspect the listing and coin at 299, 300, 899 and 900 seconds. Expect a
   fresh hit, two stale checks with unchanged JSON, then 503 with 100 seconds
   remaining on the simulated cooldown. Only two outbound calls occur.
2. In `StaleResponsesStillOpenCircuitAndRecoveryReplacesQuotes`, inspect the
   provider count before and after the recovery probe. It moves from 10 to
   11 while the refreshed listing supplies the new detail timestamp.
3. In the two `StaleDisplayPriceCannot` tests, inspect the authenticated
   requests after a stale GET. POST `/api/portfolio/transactions` with
   `{"cmcCoinId":1,"side":"BUY","quantity":1}` and then SELL, and POST
   `/api/watchlists/{id}/coins` with `{"cmcCoinId":1}` return 503 during
   cooldown. The original trade remains, membership stays empty and
   GET `/api/portfolio` retains quantity with null price and total value.

For Postman against a locally controlled provider setup, warm the
[market collection](../docs/api/MarketCache.postman_collection.json)
with `expectStale=false`. Keep the API running, simulate a sustained outage
and rerun after five minutes with `expectStale=true` and `expectedStatus=200`.
The four valid requests should return STALE with zero fresh seconds.
Restore the provider and reset `expectStale=false` after the break or
cooldown. A normal configured API can consume real quota. The debugger
steps above run entirely on fixtures.

### Local provider log files (CG-040)

Development keeps console logging and adds Serilog files under `logs/`
relative to the API content root. The first approved event opens
`backend/logs/cryptoguide-YYYYMMDD.jsonl` in the local project. Each line is
one JSON object with a UTC timestamp, level, event ID, event name, trace ID
when available and selected event fields. Restarting on the same local day
appends to the current file unless it has reached its size limit.

Only the [market events](#provider-observability-cg-040) (4001?4004) and
[Stripe events](#stripe-observability-cg-040) (4005?4007) are eligible.
`ProviderEventFormatter` checks the category, event ID, name and approved
field values. Update its allowlist and tests when adding new event vocabulary.
The files exclude message text, exceptions, request scopes, credentials,
account identifiers, URLs and SQL. Console providers keep their existing
filters. Git and the API publish output exclude the log directory. Treat
local files as private and review any excerpts before sharing them.

#### Read recent events

Run in PowerShell from the repository root after a provider event. This
example finds actual market HTTP 429 responses in the last 100 records.

```powershell
$latest = Get-ChildItem backend/logs -Filter 'cryptoguide-*.jsonl' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
$events = Get-Content -LiteralPath $latest.FullName -Encoding UTF8 -Tail 100 | ConvertFrom-Json
$events | Where-Object { $_.EventId -eq 4001 -and $_.StatusCode -eq 429 }
$events | Where-Object { $_.EventId -eq 4006 } | Select-Object Timestamp, EventType, Outcome, TraceId
```

Filter by `TraceId` to follow one request. A second delivery of the same
webhook has a different trace. Reselect the latest file after a roll.

#### Configuration and cleanup

| FileLogging setting | Default | Behavior |
| --- | --- | --- |
| Enabled | true in Development, false otherwise | Set the process environment variable `FileLogging__Enabled=false` to opt out or `true` to opt in. Restart the API after changing settings. |
| FileSizeLimitBytes | 10485760 | Roll at 10 MiB. The last event can take a file slightly over the threshold. Additional same-day files use `_001`, `_002` and so on. |
| RetentionDays | 14 | Apply age-based cleanup to matching rolled files when opening a file. No cleanup runs while the API is offline. |
| RetainedFileCountLimit | 50 | High volume can remove files sooner than 14 days. The combined limits target roughly 500 MiB per API directory. |

Use positive size and count limits and 1?3650 retention days in
`appsettings.json`. Invalid limits disable file logging with a console
diagnostic. If files are missing, check the environment, logging levels
(Information for successful operations), folder permissions and free space.
A file failure produces a generic diagnostic on standard error once per
logger lifetime. The API continues running and lost records are not replayed.

#### Verify without provider credentials

Normal test hosts disable file logging. With Docker running, run the focused
tests from the repository root. They use temporary folders, fake provider
responses and an isolated PostgreSQL database.

```powershell
dotnet test backend.Test/backend.Test.csproj -c Release --filter "FullyQualifiedName~FileLoggingTests|FullyQualifiedName~ProviderFilesRecordQuota"
```

1. Break in `WebhookEndpointTests.CheckProviderFile` after reading the file.
   Inspect `path` and `content` before the temporary directory is removed.
   Expect one market miss, one 429, one monthly quota diagnosis and one
   cooldown rejection. The signed webhook and its replay produce one
   subscription lookup, one committed creation, one processed delivery
   and one duplicate. Check that the first delivery shares its trace with
   the lookup and sync.
2. In `RestartAppendsStructuredEventsAndReleasesFile`, inspect the three
   lines after both logger factories close. The file should open exclusively.
3. In `SizeRolloverRemovesOldestFilesAtCountLimit`, three writes with a
   one-byte threshold leave two files. The age test removes only an expired
   matching file. The blocked-directory test keeps the other logger working.

### Provider observability (CG-040)

The API emits structured events for CoinMarketCap and Alternative.me. Filter
the backend console by event name or ID. Keep Information enabled for
`backend.Infrastructure` to see successful requests and cache activity.
Use `TraceId` when present to follow a request across events. Each event
includes the provider and operation (`Listings`, `Quote` or `Sentiment`).

| Event | How to interpret it |
| --- | --- |
| 4001 `ProviderAttempt` | Count these to measure HTTP attempts. Each attempt includes a one-based attempt number, elapsed `DurationMs` through response buffering, `StatusCode` when available and `Outcome`. Time excludes retry delays and JSON parsing. |
| 4002 `ProviderFailure` | Inspect `Reason` for problems such as invalid data after HTTP 200, a final CoinMarketCap request failure or exhausted credits. This event adds no HTTP attempt. |
| 4003 `ProviderBlocked` | A cooldown or open circuit prevented a send. Inspect `Reason` and `RemainingSeconds`. |
| 4004 `ProviderCache` | `Miss` selects a new fetch, `Shared` joins one in progress, `Hit` returns fresh data and `Stale` records fallback after a failed or blocked refresh. One read can produce both a miss and a stale result. |

Count only **4001 with StatusCode=429** for provider throttling. Several API
503s can follow a single 429. A retry increments the attempt number. A timeout
during backoff can end the operation without another attempt. Caller cancellation
is recorded separately from timeouts. A send can fail before reaching the
provider, and credit costs vary. Check the provider account for actual credit use.

Both typed clients disable default HTTP request logging. These events omit
URLs, cache keys, credentials, cookies, user IDs, bodies and exception details.
Keep those fields out of diagnostic captures.

#### Refresh and usage guardrails

Defaults come from `appsettings.json` and the typed clients in `Program.cs`.

- Dashboard, detail and watchlist reads run on entry without periodic price
  polling. Each API process shares concurrent fetches by cache key. Listings
  seed individual quotes with the same expiry.
- `ProviderCache` keeps CoinMarketCap prices fresh for 5 minutes, permits
  another 10 minutes for eligible stale display reads and caches sentiment
  for 1 hour. Stale prices cannot authorize simulated trades.
- Each provider has an independent cooldown. A valid Retry-After controls
  the wait, with a 60-second default. Fresh hits remain available.
- CoinMarketCap uses a 10-second total budget, 3 seconds per attempt and
  up to two retries with jittered exponential backoff starting at 250 ms.
  Three eligible failed operations open its circuit for 30 seconds.
  Alternative.me has a 5-second timeout and no retry loop.
- CoinMarketCap 429 codes 1009 and 1010 produce `DailyQuotaExceeded` and
  `MonthlyQuotaExceeded`. They stop immediate retries even with a short
  Retry-After. A later miss can try again after cooldown. The API does
  not track account balances or predict the next quota reset.

#### Verify without provider credentials

Run from the repository root with the fake handlers. No running API is needed.

```powershell
dotnet test backend.Test/backend.Test.csproj -c Release --filter "FullyQualifiedName~MonthlyQuotaBlocks|FullyQualifiedName~LogsOneTimed|FullyQualifiedName~ExhaustedQuota|FullyQualifiedName~SentimentStillLoads|FullyQualifiedName~RetainedListingAndDetails"
```

These tests capture structured fields in memory. In the debugger, inspect
`_marketLog.Events` and `_cacheLog.Events` in
`MonthlyQuotaBlocksFiveMissesWithoutAdditionalProviderAttempts`.

1. After six requests, expect six 503s, one handler call, one 429 attempt,
   one monthly quota diagnosis and five cooldown blocks.
2. Step over the 60-second fake clock advance. The listing succeeds on the
   second handler call. The detail read logs a quote hit with no third call.
3. In `LogsOneTimedAttemptPerSendWithoutHeadersOrProviderDetails`, inspect
   `_log.Events` for 500, 500 and 200 with attempt numbers 1 through 3.
   Check the structured fields and rendered messages for the dummy secret
   markers. Neither marker should appear.
4. In `SentimentStillLoadsDuringCoinMarketCapCooldown`, confirm the sentiment
   request succeeds while the second market miss remains blocked.

### Market DTO mapping (CG-006)

`CoinDto` lives in `Features/Markets/Contracts` and `CoinMapper` in
`Features/Markets/Mapping`; provider response models stay in
`Infrastructure/ExternalApis/CoinMarketCap/Models`. `CoinMapper` selects the
quote whose `symbol` is `USD` from the provider's `quote` array and maps it to
these JSON fields:

| Field | Source |
|---|---|
| `id` | Coin `id` |
| `name` | Coin `name` |
| `symbol` | Cryptocurrency symbol, such as `BTC` |
| `rank` | Coin `cmc_rank` |
| `priceUsd` | USD quote `price` |
| `marketCapUsd` | USD quote `market_cap` |
| `volume24hUsd` | USD quote `volume_24h` |
| `change24hPercent` | USD quote `percent_change_24h` |
| `lastUpdatedUtc` | USD quote `last_updated`, normalized to UTC |

Prices, market cap, volume and percentage change use `decimal`. Timestamps use
`DateTimeOffset` and are serialized as ISO 8601 with a UTC offset. The timestamp
is the provider's quote update time, not the time our backend fetched it.

**Chosen filtering rule:** returned DTOs have required, non-nullable name,
symbol, rank, price, market cap, volume, percentage change and update timestamp.
Provider models allow missing values so one incomplete coin does not prevent
other complete coins from being returned. The mapper skips a coin if its name
or symbol is blank, its rank is missing, its USD quote is missing, or any of
the required quote values is missing. Negative prices are rejected; zero
prices and negative percentage changes are allowed.

Incomplete records are omitted, never replaced with null list entries or
invented zero values. A successful provider response with no complete coins
returns HTTP 200 with `{"data":[]}`. HTTP failures, malformed JSON and timeouts
remain errors with the statuses documented above.

This strict output contract is the owner's chosen implementation decision;
the product backlog is unchanged. Mapper tests cover field selection, missing
data, negative/zero prices and UTC conversion. Endpoint tests verify the DTO
contract, mixed complete/incomplete results and all-incomplete results without
live provider requests.

### Local secrets

Get a Basic API key from the [CoinMarketCap developer portal](https://pro.coinmarketcap.com/).
Add `CoinMarketCap__ApiKey` from `.env.example` to the ignored root `.env`,
fill in the value locally and restart the API. Startup requires a nonempty key.
An environment variable with the same name overrides the file and works outside
Development. Keep the key out of frontend settings, URLs and version control.
Rotate exposed keys in the provider portal. Automated tests use a fake key.

Local database credentials live in the ignored root `.env`, shared by Compose
and the backend in Development. Never commit actual credentials. Outside
Development, supply credentials through environment configuration.

### Hosted Checkout (CG-030)

`POST /api/billing/checkout` uses the Identity cookie and a current antiforgery
header. Send no body or query parameters. The API derives the user from claims
and uses the configured recurring Price with quantity one. Stripe.net 53.3.0
uses its bundled API version for Checkout Session creation and retrieval.
Success returns 200 with `data.checkoutUrl`. The client navigates to Stripe.
The server sets both return URLs from `Stripe__FrontendOrigin` (default
`http://localhost:5173`). Only HTTPS or loopback HTTP origins are accepted.

CG-031 serializes Checkout by account with a PostgreSQL advisory lock.
`CheckoutAttempts` stores the latest session ID and creation key per user.
The database preserves attempts across restarts. Session URLs stay out of storage.

### Checkout recovery (CG-041)

The API commits a random key before the Stripe POST. If the response is lost,
another click reuses that key for **less than 23 hours from reservation**.
Retries never restart the clock. This leaves an hour of margin before
[Stripe can prune keys](https://docs.stripe.com/api/idempotent_requests).
Stripe can replay even a 500 or the original open-session response. The API
saves a returned ID and retrieves current status before redirecting. If that
GET fails, the next click only needs the ID. Each request issues at most one
Checkout creation operation, including when a replay reveals an expired
session. In that case retry once to replace the confirmed expired session.

At 23 hours or later, if there is still no ID, a user retry triggers one
[session list request](https://docs.stripe.com/api/checkout/sessions/list)
covering the original 23-hour interval with five minutes of clock tolerance
on each side. Keep the API clock synchronized and use the same sandbox.
The backend filters by subscription mode and the signed-in user's reference.
One match is saved and checked by ID. A complete result with no match permits
a new key, including after a cached 500. Multiple matches, invalid results
or more than one page (100 sessions across the sandbox) block creation with
502. A transient lookup failure returns 503 and retains the attempt.

For repeated failures, check the 4005 entries for `CheckoutCreate`,
`CheckoutList` and `CheckoutGet` in the request trace. With authorized sandbox
access, verify the account, creation window, session status and webhook
delivery history privately. Escalate ambiguous or paginated results for
review before attempting repair. Do not clear the attempt or grant access
manually. This lookup runs only on Checkout retries. A separate
[background worker](#subscription-recovery-cg-0411) repairs known subscriptions.

Any subscription other than `canceled` or `incomplete_expired` returns 409,
including an active subscription scheduled to end and a past-due subscription.
A completed Checkout also blocks until its own Stripe subscription ID has
a terminal status for this account. If the webhook was missed, investigate
delivery before retrying. An unrelated older cancellation cannot release it.
After confirmed cancellation the next click starts a fresh Checkout.

Guests receive 401. Missing antiforgery headers or submitted input return
400. Invalid provider responses and configuration errors from Stripe map to
502. Rate limits, timeouts and provider outages map to 503. Each SDK operation
has a six-second cancellation budget. Tests replace the SDK transport and use
a disposable PostgreSQL database. See [API examples](../docs/api/Billing.http)
and [manual sandbox checks](../README.md#hosted-premium-checkout-cg-030).

## Stripe observability (CG-040)

Filter the API logs by event name or ID. Keep Information enabled for
`backend.Infrastructure.ExternalApis.Stripe` and `backend.Features.Billing`.
Use the same `TraceId` to follow one webhook request through subscription
retrieval and persistence. Separate deliveries and Checkout requests have
their own traces. The logs intentionally omit account and payment identifiers.

| Event | Meaning |
| --- | --- |
| 4005 `ProviderOperation` | One Stripe.net operation, including SDK retries and response validation. Look for `CheckoutCreate`, `CheckoutGet`, `CheckoutList`, `PortalCreate` or `SubscriptionGet`, elapsed `DurationMs`, final `Outcome` and `StatusCode` when available. |
| 4006 `BillingWebhook` | One webhook processing outcome. Only verified, supported events include an event type. |
| 4007 `SubscriptionSync` | A committed subscription write. Compare previous and current statuses, the current scheduled cancellation flag and `Created`, `Updated` or `Unchanged`. Unrecognized statuses appear as `Unknown`. |
| 4008 `SubscriptionRecovery` | Pass start, safe failure category or completion counts and elapsed time. |

A final 429 appears as `RateLimited`. A recovered intermediate 429 can be
invisible because [Stripe.net retries internally](https://github.com/stripe/stripe-dotnet#automatic-retries).
Portal creation and recovery lookups use zero SDK retries. All five operations keep their
six-second cancellation budget. Caller cancellation is separate from timeout.
Do not add operation counts to the market HTTP attempt count.

### Investigate a delayed Premium update

1. Check for a webhook delivery. `Rejected` includes invalid signatures,
   malformed input and live-mode events. `Ignored` means a verified event
   was unrelated to subscription processing. `Duplicate` skips the lookup
   because that event was already recorded.
2. For `ProviderFailed`, inspect the matching `SubscriptionGet` outcome.
   `ValidationFailed` means the subscription failed plan or account checks.
   `PersistenceFailed` indicates a database error. Failed attempts can be
   retried without a committed success event.
3. For `Processed`, inspect `SubscriptionSync` on the same trace.
   A late invoice can produce `Unchanged` because the API fetches current
   Stripe state. A single subscription's status cannot establish account-wide
   Premium access. Check the authenticated entitlements response separately.
   A successful Checkout operation alone never grants access.

### Verify with local fixtures

Start Docker and run this from the repository root. Tests use fake Stripe
responses, signed fixtures and isolated PostgreSQL. No Stripe CLI listener
or provider credentials are needed.

```powershell
dotnet test backend.Test/backend.Test.csproj -c Release --filter "FullyQualifiedName~StripeCheckoutClientTests|FullyQualifiedName~StripePortalClientTests|FullyQualifiedName~StripeSubscriptionClientTests|FullyQualifiedName~WebhookEndpointTests"
```

In the debugger, inspect the recording loggers' `Events` collections.

- In `CreateAndRetrieveLogTimedOperationsWithoutSessionDetails`, expect
  two successful SDK operations. Check `_log` for timing and the absence
  of session URLs, keys and user identifiers.
- In `ConcurrentAndRepeatedDelivery_ProcessesOnce`, stop before the next
  payment event. Four deliveries yield one lookup in `_operations`, one
  sync, one processed delivery and three duplicates in `_log`.
- In `FailedLookupAndFailedSave_LeaveEventRetryable`, expect provider and
  persistence failures with no sync. After recovery the same event produces
  one committed creation and one processed delivery.

## Subscription recovery (CG-041.1)

The API starts a recovery worker after startup migrations. One instance holds
a PostgreSQL advisory lock on a dedicated session between passes. Other instances
check for leadership each interval. Recovery reads known subscriptions by ID,
including expired active rows and failed payments. It skips terminal `canceled`
and `incomplete_expired` rows. The worker never creates or cancels subscriptions,
inserts webhook events or discovers purchases missing from the database.

Each sandbox GET uses the same transaction lock and identity, customer, account,
product and price checks as a webhook. An unchanged recovery leaves the row alone.
Entitlements and protected requests continue to read PostgreSQL locally. Reload
the UI to see a change after synchronization.

| SubscriptionReconciliation setting | Default | Effect |
| --- | --- | --- |
| Enabled | true | Set `SubscriptionReconciliation__Enabled=false` to disable scheduled reads before starting the API. |
| Interval | 00:05:00 | Wait after a completed pass or worker failure. The first pass starts immediately. |
| BatchSize | 20 | Rows per database page. Continue to the end of the scan. |
| Spacing | 00:00:01 | Minimum pause between sequential lookups in a pass. |

With healthy dependencies, budget 10 seconds per row including lock acquisition
and the 6-second Stripe timeout, plus spacing and database paging overhead.
For N eligible rows at startup allow up to `10N + max(N-1, 0)` seconds plus
overhead. For a missed change during a running pass allow the rest of that pass,
the interval and one full pass. With 20 rows taking at most a second each,
the startup scan takes up to 39 seconds plus overhead. A stable 20-row scan
revisits each row in about 5 minutes 40 seconds or less under those conditions.
Timeouts, throttling, failed verification or unavailable dependencies delay repair.

Inspect event 4008 for `Checked`, `Updated`, `Unchanged`, `Failed` and `DurationMs`.
Check 4005 for the HTTP outcome and 4007 for committed changes. If a plan stays stale,
check the following before any manual intervention.

- No start or zero checks — confirm the worker is enabled, inspect the leader's
  logs and verify that the subscription exists locally. Check initial webhook delivery.
- `ValidationFailed` — privately compare the account metadata, ownership and
  configured sandbox product and price. Keep identifiers out of logs.
- `RateLimited` — wait for `RemainingSeconds`. The worker respects Retry-After
  and applies exponential backoff with jitter. Each row gets one attempt per pass.
- `AuthenticationFailed` stops the pass. Check sandbox configuration privately.
  For `ProviderFailed` or `Timeout`, check connectivity and the sandbox response.
  A missing subscription or invalid payload cannot prove cancellation.
- `PersistenceFailed` or `PassFailed` — check PostgreSQL availability, migrations
  and worker health. The next pass retries eligible rows. Failed checks preserve
  verified state and never extend expiry. Avoid editing rows or granting access manually.

See the [manual and automated checks](../README.md#missed-subscription-webhooks-cg-0411).

## Subscription webhooks (CG-031)

`POST /api/billing/webhook` accepts raw UTF-8 Stripe snapshot events up to
1 MiB. Only this billing action allows anonymous requests without antiforgery.
Stripe.NET validates `Stripe-Signature` against `Stripe__WebhookSecret` with
a five-minute tolerance. Invalid signatures, malformed payloads and live
events return 400. Verified unrelated events return 200 without a database write.

Checkout completion, subscription creation/update/deletion and paid or failed
subscription invoices trigger a fresh sandbox subscription lookup. The API
requires one item matching the configured price and product, an existing
account from subscription metadata and consistent ownership. Mismatches
return 400. Provider failures return 503 and database failures return 500.
Investigate persistent failures since Stripe can retry any non-2xx delivery.

A PostgreSQL transaction holds a per-subscription advisory lock across the
bounded lookup and save. This prevents concurrent deliveries from committing
stale snapshots. Subscription state and the unique event ID commit together.
Successful deliveries and duplicates return an empty 200. No entitlement
is granted here. See [manual checks](../README.md#stripe-webhooks-cg-031).

### Customer Portal (CG-035)

`POST /api/billing/portal-session` requires the Identity cookie and a
current antiforgery header. Send no query or body. A successful response
contains only `data.portalUrl` and is marked no-store. Treat the URL as
private. Stripe.NET 53.3.0 creates a fresh session with its bundled API
version, a six-second timeout and no network retries. The return URL is
the configured frontend origin plus `/premium?portal=return`.

Guests receive 401. Invalid tokens or supplied parameters return 400.
The server checks the signed-in user's configured-price subscriptions
with active unexpired access or status past_due or unpaid. Exactly one distinct customer
must qualify and no other account may reference that customer, even in
historical rows. Otherwise the API returns 409 without contacting Stripe.
Invalid sessions and provider configuration errors return 502. Temporary
failures, rate limits and timeouts return 503. See the
[sandbox checks](../README.md#stripe-customer-portal-cg-035).

### Premium entitlements (CG-032)

`GET /api/billing/entitlements` takes no body or parameters. Use the Identity
cookie. Guests receive 401. Signed-in users receive 200 with `Cache-Control:
no-store`. The server ignores query overrides and uses only the signed-in ID.

```json
{"data":{"isPremium":false,"plan":"Free","currentPeriodEndUtc":null,"cancelAtPeriodEnd":false,"canManageBilling":false}}
```

`BillingService.GetEntitlementsAsync` reads local subscriptions synchronized by webhooks and recovery on each
request. Only the configured Premium price qualifies. Among qualifying rows,
the latest end wins, preferring renewal over scheduled cancellation on ties.
Premium responses use `isPremium: true`, plan `Premium`, the UTC end and the
stored cancellation flag. No Stripe request or renewed login is needed.
The flag covers classic period-end cancellation and a flexible subscription
whose Stripe `cancel_at` equals the item's period end. Reversing the
scheduled cancellation clears the flag on the next verified update.
`canManageBilling` follows the customer lookup above independently of
Premium access. The portal endpoint repeats this lookup for every launch.

| Stored state | Access |
| --- | --- |
| Active with a future period end, including scheduled cancellation | Premium until that instant |
| Missing, null end, expired or exactly at the end | Free |
| Canceled, trialing, past_due, unpaid, incomplete, incomplete_expired, paused or unknown | Free |

There is no grace period. A delayed renewal can temporarily return Free
until the verified update arrives. Payment failure follows synchronized
subscription status. Checkout redirects alone grant nothing.

Apply `[Authorize(Policy = PremiumRequirement.Policy)]` to Premium-only actions
and retain owner filtering. Use the same service for mixed-plan limits.
The Development-only `GET /api/billing/premium-check` uses that policy and
returns 401 for guests, 403 for Free or 200 for Premium. It accepts no body.
Try [Postman](../README.md#premium-entitlements-cg-032) or Swagger with the
same signed-in cookie.

### Billing scenario checks (CG-036)

Run the [focused billing tests](../README.md#local-billing-scenarios-cg-036).
For manual inspection, debug the following tests in
`backend.Test/Integration/Features/Billing`. In `CheckoutEndpointTests.AssertAccess`,
compare the plan from `GET /api/billing/entitlements` with the response from
`GET /api/billing/premium-check` in the same session. Expect Free with 403
or Premium with 200. A 401 would mean the session was lost.

| Test | What to verify |
|---|---|
| `PaidInvoiceRestoresAccessAndLateFailureCannotRevokeIt` | Start Free. A paid invoice with active status grants Premium. A failed payment with past_due removes it. Recovery restores Premium and a delayed failure leaves it intact. Check that the row ID and owner stay the same across four distinct events. |
| `CancellationWebhookAllowsImmediateRepurchaseAndPreservesHistory` | Scheduling cancellation keeps Premium with `cancelAtPeriodEnd` true. Effective cancellation returns Free. A new subscription can then grant Premium. |
| `LatePaidInvoiceCannotRestoreCanceledAccess` | The delayed paid invoice has a new event ID. All three events are recorded and the subscription stays canceled with Free access. |
| `ConcurrentAndRepeatedDelivery_ProcessesOnce` | In `WebhookEndpointTests`, inspect `_stripe.Calls`, `original` and `afterReplay`. Concurrent and sequential copies receive 200 with one lookup, one event and unchanged status and update time. A new ID triggers a second lookup and stores past_due. |
| `RejectedWebhooksKeepUserFreeAndAllowValidRetry` | Missing, invalid, altered or expired signatures and a signed live-mode fixture return 400. Check zero subscription lookups, no subscription or event rows and Free access. A valid sandbox fixture with the same ID succeeds and grants Premium. |

To investigate event ordering, break in `BillingService.ProcessWebhookAsync`
after the subscription lookup. Compare `notification.Type` with `current.Status`.
A delayed failure can arrive while the subscription is active. The lookup
determines the saved status. A processed ID returns before that lookup.

### Premium features (CG-033)

Import the [Postman collection](../docs/api/PremiumFeatures.postman_collection.json).
Keep cookies enabled and clear localhost cookies before starting. Run folder 1 signed out.
Run all of folder 2 in order to create a fresh local Free account and sign in automatically.
No environment variables are needed. Expect 200, 201, 204, 200, 200. Run folder 3
while signed in, then run 7 to sign out. Run each folder separately.
After logout, choose exactly one Premium setup folder before running 4.

- **3A** signs into an existing Premium account. Send the first token request, then open
  Login > Body > raw > JSON. Replace both placeholders with the account email and
  password for this send only. Do not save or share credentials. Alternatively set
  local `cg33Email` and `cg33Password` variables. Expect 204, then send the remaining
  two requests to refresh the token and confirm Premium.
- **3B** creates a fresh account and starts sandbox Checkout with no credentials to configure.
  Keep Stripe webhook forwarding running. Open the last response's `data.checkoutUrl`
  privately in a browser and [complete sandbox Checkout](../README.md#hosted-premium-checkout-cg-030).
  Keep the Postman cookies. The browser does not need to be signed in.

Run the first request in 4 until `isPremium` is true. A 401 means the session is missing.
A Free plan after Checkout means Premium is unconfirmed. Check webhook delivery before
continuing. Do not sign out between setup and the Premium checks. Folder 6 optionally
records a simulated BUY. Repeat 4 to compare CSV transaction IDs with the owner's history.
The export streams all pages oldest first and uses stored prices even if quotes are offline.

Folder 5 creates a persistent list and temporarily adds BTC. Run only with a spare slot.
On a disposable Premium account repeat up to five lists including the default, then send
only the create request again and expect 409. POST /api/watchlists accepts a nonblank
name up to 100 characters. Invalid input returns 400. Free users receive 403.
Coin additions return 409 for duplicates or full lists (10 Free, 50 Premium).
On downgrade the default list retains all entries and allows removals. Further additions
require fewer than ten entries. Other lists are hidden until Premium resumes.

GET /api/portfolio omits Premium fields for Free accounts. Premium adds totalCostBasisUsd,
totalUnrealizedPnlUsd and per-holding costBasisUsd, unrealizedPnlUsd and allocationPercent.
Missing quotes prevent total profit and allocation. A zero portfolio value also prevents
allocation. Unavailable Premium metrics are omitted. Cost basis uses remaining units
at the weighted average buy price.
