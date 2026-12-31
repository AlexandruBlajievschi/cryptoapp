# CryptoGuide — Product Requirements, Architecture and Engineering Backlog

**Project status:** Planning baseline v1.0  
**Date:** 13 November 2026  
**Roles:** Developer — the project owner; Product Owner / Tech Lead — ChatGPT  
**Mode:** Learn by implementing manually. No complete solution is provided in advance.

## 1. Product vision

CryptoGuide is an educational cryptocurrency web app for beginners. Visitors learn concepts, explore market data, and practise with a **simulated** portfolio. Accounts unlock watchlists and saved progress. A Stripe **sandbox** subscription unlocks Premium capabilities. CryptoGuide does **not** execute trades, custody assets, accept deposits, or provide personalised financial advice.

### Target users
- **Guest learner:** wants to understand cryptocurrency and look up coins.
- **Registered beginner:** wants a watchlist, learning progress and a virtual portfolio.
- **Premium learner:** wants multiple watchlists, deeper portfolio insights and exports.

### Success criteria for the first release
- A guest can browse market information and complete public beginner lessons.
- A registered user can save favorites, complete quizzes and record virtual trades.
- A sandbox subscriber receives server-enforced Premium entitlements and can manage the subscription.
- Market API failures, payment problems and invalid input are handled deliberately.
- Core workflows have repeatable tests and can be demonstrated locally at zero provider-charge cost.

## 2. External API selection and costs

| Provider | Proposed role | Free access (checked 13 Nov 2026) | Restrictions / decision |
|---|---|---|---|
| CoinMarketCap (CMC) | Main market data and coin metadata | Keyless subset, or Basic tier: 15,000 monthly call credits, 50 requests/min | Basic advertises commercial use; endpoint credit costs vary. Primary provider. |
| Alternative.me `/fng/` | Fear & Greed market sentiment | Public free endpoint | Must attribute immediately next to the visualisation, including commercial display. |
| Stripe | Hosted Checkout, subscriptions, webhooks, billing portal | Sandbox test transactions move no real money | **Only sandbox** in v1. Live charges have fees. |
| CoinGecko | Development-only comparative market data | Demo: 10,000 calls/month, 100/min | Free Demo is **not** commercially licensed. Not an automatic production fallback. |
| CoinPaprika | Development-only comparative market data | Free: 20,000 calls/month/IP | Free is personal/non-commercial; redistribution is restricted. Not a production fallback. |
| DefiLlama | Optional DeFi education expansion | Selected public endpoints require no key | Paid endpoints and terms differ. Defer. |

Primary documentation:
- CMC: https://coinmarketcap.com/api/pricing/ and https://coinmarketcap.com/api/documentation/pro-api-reference/keyless-public-api/
- CMC API practices: https://coinmarketcap.com/api/documentation/guides/best-practices/
- Alternative.me: https://alternative.me/crypto/fear-and-greed-index/
- Stripe testing: https://docs.stripe.com/testing
- Stripe subscription webhooks: https://docs.stripe.com/billing/subscriptions/webhooks
- Stripe billing pricing (Netherlands): https://stripe.com/en-nl/billing/pricing
- CoinGecko: https://www.coingecko.com/en/api/pricing and https://support.coingecko.com/articles/1043089972-what-are-the-differences-between-commercial-and-custom-licenses
- CoinPaprika: https://coinpaprika.com/api/pricing
- .NET HTTP resilience: https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience

**Practical cost guardrails:** Run PostgreSQL, API and React locally. Use CMC keyless for the first integration and a free Basic key when appropriate. Cache read responses, display freshness timestamps, limit client refreshes, and monitor API credits. Do not enable Stripe live keys. Hosting/domain/email services and a production launch may cost money later, even if local development does not.

**Historical prices:** Do not promise historical BTC/ETH OHLCV from the CMC Basic plan. Access varies by endpoint/plan; keyless DEX candles are not interchangeable with a CEX coin-wide price chart. A general coin price chart is a *Could* item until a permitted, cost-free source and licence are validated. Never bulk-store third-party price history beyond licensing permission; legitimate operational caching is allowed subject to terms.

## 3. MoSCoW requirements

### MUST — essential to v1
| ID | Requirement | Acceptance criteria |
|---|---|---|
| FR-01 | Public crypto market dashboard | Guest can load top 50 coins with price, rank, market cap and 24h change; data shows source and as-of time. |
| FR-02 | Coin details | Stable CMC ID routes to coin summary, price, 24h change, market cap and volume; unknown ID yields useful 404 state. |
| FR-03 | Learn basics | At least 6 beginner lessons and a searchable or browsable glossary; basic content is readable without an account. |
| FR-04 | Quizzes | At least one quiz; backend validates answers; signed-in users have persisted completion status. |
| FR-05 | Accounts | User can register, sign in, sign out; authenticated endpoints are protected and no other user’s private data is returned. |
| FR-06 | Free watchlist | A signed-in free user can save up to 10 unique CMC coin IDs in a default watchlist. |
| FR-07 | Simulated portfolio | A signed-in user records virtual buy/sell operations and sees quantity, current price, average buy price, current value and unrealised P/L percentage per holding; balance cannot go negative. No actual order placed. |
| FR-08 | Stripe subscription sandbox | A signed-in user completes test Checkout; verified webhooks control subscription state; cancel and failed-payment cases are handled. |
| FR-09 | Premium permissions | Server restricts advanced tools. Premium includes multiple watchlists (max 5, up to 50 coins each) and additional reports/export. A frontend-only Premium badge is insufficient. |
| FR-10 | Safe and understandable UI | Responsive layout, loading/error/empty states, accessible text and controls, clear simulated-data and education disclaimers. |
| NFR-01 | Security baseline | Server-side input validation, secure password handling via ASP.NET Core Identity, no secrets in Git/client, Stripe webhook signature verification, scoped queries by user ID. |
| NFR-02 | Functional correctness | Every feature has manual acceptance evidence; critical business logic and Premium access have automated tests. |

### SHOULD — important and planned
| ID | Requirement | Acceptance criteria |
|---|---|---|
| FR-11 | Search and sorting | Search the loaded coin universe by name/symbol; users can sort by rank, price and 24h change without invalid results. |
| FR-12 | Market sentiment | Fear & Greed indicator includes current score, meaning, last-updated text and inline Alternative.me credit. |
| FR-13 | Free-tier efficiency and resilience | Backend caches market requests; timeout/retry/backoff/circuit-breaker and stale-cache fallback are tested against failures. |
| FR-14 | Subscription management | Customer can open Stripe billing portal and cancel in sandbox; access follows authoritative subscription status. |
| FR-15 | Portfolio analytics | Premium can see allocation percentages, total cost basis and unrealised gain/loss in USD; CSV export includes only owner’s virtual transactions. |
| NFR-03 | Observability | Structured logs, useful correlation IDs and safe error responses exist; API usage and failure scenarios are measurable. |

### COULD — later opportunities
| ID | Requirement | Acceptance criteria |
|---|---|---|
| FR-16 | Historical price charts | Chart only if a permitted free endpoint/licence is verified; missing data displays honest unavailability. |
| FR-17 | Multiple fiat currencies | Price conversions supported for at least USD/EUR if free-tier credits remain sufficient. |
| FR-18 | Advanced lesson paths | Further lessons on DeFi, custody, tokenomics, and risk with quizzes and saved progress. |
| FR-19 | Simple alerts | User-managed price threshold alerts, only if a cost-free and reliable delivery model is designed. |
| FR-20 | DefiLlama exploration | Educational DeFi metrics with definitions, source credits, and no unsupported financial claims. |

### WON'T — explicitly out of scope for v1
- Real crypto trading or exchange orders.
- Custodial wallets, seed phrases, or storing private keys.
- Paid market-data providers, real Stripe charges, or a production billing launch.
- AI investment recommendations / predictive buy-or-sell signals.
- Mobile native apps, microservices, Kubernetes, and deployment to paid cloud infrastructure.

## 4. Product and UX design

**Design direction:** Calm, beginner-friendly fintech. Light background, navy typography, restrained blue/teal accents; green/red changes must include +/− signs and text, not color alone. Uncluttered cards, short definitions near each financial term. Mobile-friendly at small widths. An accessible dark mode is optional later.

**Navigation:** Dashboard · Learn · Watchlist · Portfolio · Premium · Account. Guests can see Dashboard, Learn and Premium pricing, but prompts to sign in when saving data.

**Screens:**
1. **Dashboard `/`** — top-line market overview, small sentiment card, searchable/sortable top 50 table, CTA to learn a term.
2. **Coin details `/coins/:id`** — identity, price, change, market cap, volume, explanation of metrics, save-to-watchlist action.
3. **Learn `/learn` and `/learn/:slug`** — category list, lessons, glossary, quiz, completion feedback.
4. **Watchlists `/watchlists`** — saved coin entries with current prices, add/remove; Premium multi-list controls.
5. **Portfolio `/portfolio`** — virtual holdings, value, buy/sell simulation, transaction history; clearly labelled “Simulation”.
6. **Premium `/premium`** — comparison of benefits, Stripe-hosted Checkout in sandbox, billing management.
7. **Account `/account`** — authentication, profile basics, subscription state.

**UI states for every screen:** Loading skeleton or indicator; normal data; empty state with useful action; recoverable failure with retry; expired/stale market-data message as appropriate.

**Accessibility:** keyboard focus, semantic forms/tables, labels for controls, sufficient contrast, mobile overflow handling, accessible notification text.

## 5. Architecture and engineering conventions

**Style:** Modular monolith. One deployable .NET API and one React SPA. Avoid premature microservices, generic repositories, CQRS frameworks, Redis and message brokers.

```
React + TypeScript (Vite)
  -> /api (single-origin proxy in development)
ASP.NET Core Web API (.NET 10 LTS)
  -> feature/application services
  -> market adapter (ICryptoMarketProvider) -> CoinMarketCap
  -> sentiment adapter -> Alternative.me
  -> billing adapter -> Stripe
  -> EF Core -> PostgreSQL (Docker local)
  -> in-memory cache (added later)
```

**Backend:** ASP.NET Core Web API (.NET 10 LTS), dependency injection, `IHttpClientFactory` typed clients, async IO, EF Core migrations, ASP.NET Core Identity for password hashing/authentication, server-side authorization and validation, xUnit tests. For a same-origin SPA, prefer secure HttpOnly auth cookies with antiforgery protections on state-changing requests. Configure Vite `/api` proxy locally; re-evaluate deployment-origin behavior before launch. Do not build a homegrown password hashing or JWT security system.

**Frontend:** React, TypeScript strict mode, Vite, React Router, CSS modules or plain CSS to learn layout. First build data fetching with simple `fetch`/hooks so it is understood; later introduce TanStack Query if duplicate loading/caching logic justifies it. Vitest/React Testing Library added when frontend tests are due.

**Proposed structure:**
```
cryptoguide/
  backend/
    CryptoGuide.Api/
      Features/Markets, Features/Learning, Features/Watchlists,
      Features/Portfolio, Features/Billing, Features/Auth
      Infrastructure/ExternalApis, Infrastructure/Persistence
    CryptoGuide.Tests/
  frontend/
    src/pages, src/components, src/features, src/api, src/types
  docs/
  docker-compose.yml
  README.md
```

**API contract conventions:** `/api/...` JSON; standard HTTP status codes; unique integer CMC ID instead of symbols; UTC timestamps in ISO 8601; server handles pagination, validation, and entitlement checks; monetary values represented with appropriate precision (C# `decimal`) rather than `double` for holdings and prices; never expose provider-specific response envelopes as public API contracts.

**Potential endpoints (design targets; evolve during implementation):**
```
GET    /api/health
GET    /api/market/coins?limit=50&page=1
GET    /api/market/coins/{coinId}
GET    /api/market/global
GET    /api/market/sentiment
GET    /api/learning/glossary
GET    /api/learning/lessons
GET    /api/learning/lessons/{slug}
POST   /api/learning/quizzes/{quizId}/submissions
GET    /api/me/progress
GET    /api/auth/antiforgery
POST   /api/auth/register
POST   /api/auth/login
POST   /api/auth/logout
GET    /api/me
GET    /api/watchlists
POST   /api/watchlists
POST   /api/watchlists/{id}/coins
DELETE /api/watchlists/{id}/coins/{coinId}
GET    /api/portfolio
GET    /api/portfolio/transactions
POST   /api/portfolio/transactions
GET    /api/billing/entitlements
POST   /api/billing/checkout-session
POST   /api/billing/portal-session
POST   /api/billing/webhook
GET    /api/portfolio/export.csv
```

**Core data model:**
- `AppUser` (Identity-provided ID, account fields)
- `Lesson`, `Quiz`, `Question`, `AnswerOption`, `UserLessonProgress`
- `Watchlist` (`Id`, `UserId`, `Name`), `WatchlistItem` (`WatchlistId`, `CmcCoinId`, unique pair)
- `VirtualPortfolio` (`Id`, `UserId`, quote currency initially USD)
- `VirtualTransaction` (`Id`, `PortfolioId`, `CmcCoinId`, `Side`, `Quantity`, `UnitPriceUsd`, `OccurredAtUtc`)
- `BillingSubscription` (`UserId`, `StripeCustomerId`, `StripeSubscriptionId`, `Status`, `CurrentPeriodEndUtc`)
- `ProcessedStripeEvent` (`EventId` unique, `ProcessedAtUtc`) for webhook idempotency

**Portfolio semantics:** BUY/SELL events are virtual, recorded at a clearly displayed current/reference price. No margin, leverage, shorting or fees. The portfolio starts with zero holdings; user may simulate a BUY without a cash-balance model. SELL is rejected when owned quantity is insufficient. The basic view includes weighted-average buy price and unrealised P/L percentage per holding. Premium adds allocation, total cost basis and unrealised P/L in USD. These figures are educational.

**Security invariants:** All user-owned rows filtered by server-derived authenticated user ID; never trust a submitted user ID, role, `isPremium` flag, or client-provided Stripe status. Webhook signature validation over raw body. Checkout success redirect is never proof of payment. Validate all limits server-side. Store keys only in local user-secrets/environment variables, never commit them.

**Resilience strategy (after integrations work):**
- Market reads: shared cache + clearly labelled data age; bounded timeout; small exponential backoff for 429/5xx with jitter; circuit breaker; stale-cache fallback; graceful partial UI.
- Stripe operations: do **not** blindly retry subscription-creating POSTs. Use Stripe idempotency keys where supported, deduplicate webhook event IDs, handle out-of-order events by consulting authoritative subscription state when needed, and keep Premium entitlements consistent.
- Never retry invalid 4xx requests (except rate-limit handling) or repeatedly consume exhausted free API credits.

## 6. Ordered backlog

Each ticket below is scoped to a small, demonstrable slice. Every acceptance criterion (AC) must be shown working before the ticket is moved to Done. `M` = Must, `S` = Should, `C` = Could; `S/M/L` effort estimates are relative, not hours.

### Milestone A — Foundation (Sprint 0)

**CG-001 — Initialize repository and working backend (M, S)**
- AC: Git repository contains `backend`, `frontend`, `docs`, `.gitignore`, initial README.
- AC: An ASP.NET Core API created by hand runs locally; `GET /api/health` returns HTTP 200 with a simple JSON `status` value.
- AC: A meaningful first commit exists; `dotnet build` succeeds; no generated build folders are tracked.

**CG-002 — Initialize React/TypeScript frontend (M, S)**
- AC: Vite + React + TypeScript strict mode starts locally and displays a CryptoGuide landing shell.
- AC: Top navigation works at desktop and mobile widths; code is committed.

**Status: Done. Implementation verified 12 December 2026.**

- Vite + React landing shell uses application TypeScript strict mode and TanStack Router with seven lazy page routes.
- Headless Microsoft Edge checks at 1440x900 and 320x740 verified all seven navigation links by click and Tab/Enter, direct URL refresh, a single correct active-page indicator, visible keyboard focus and no horizontal overflow. Navigation stays on one row at desktop width and wraps at mobile width.
- Skip-to-content focus, unknown-URL NotFound rendering and navigation back Home passed at both widths; no browser runtime errors were observed. Desktop and mobile screenshots were visually inspected.
- Validation: `npm run lint`, `npm run format:check` and `tsc -b` passed. No production bundle was generated for this verification.
- Changes are included in the `feat(frontend): CG-002 complete responsive landing shell and routing` commit.

**CG-003 — Connect frontend to backend (M, S)**
- AC: React calls `/api/market/coins?limit=50` through the Vite development proxy and renders a basic coin list on Dashboard. TanStack Query caches results; each API request lives in its own file under `frontend/src/api/`.
- AC: Loading, empty results and failures have distinct plain UI states. An unavailable backend shows a controlled error and a retry action, not an infinite spinner or unexplained crash.
- AC: Request and response can be inspected using browser DevTools and Postman.

**Status: Done. Developer confirmed browser, Postman and backend stop/restart/retry acceptance on 12 December 2026.**

Scope was adjusted to use the existing market endpoint instead of recreating a temporary health endpoint. TanStack Query supplies a shared in-memory cache; the API request lives in `frontend/src/api/getMarketCoins.ts`. Dashboard remains unstyled for this ticket; the market table and presentation belong to CG-008.

- Real backend: headless Edge requested `/api/market/coins?page=1&limit=50` through Vite, received HTTP 200 and rendered all 50 coins.
- Temporary local API: browser checks verified loading, empty data, HTTP failure, malformed JSON/response envelope, 15-second timeout, manual retry recovery and a stopped backend. Navigating away and back reused fresh data without another request; no browser runtime errors occurred.
- ESLint (including Query recommended rules), Prettier and TypeScript checks passed. No production bundle was generated. DevTools and Postman inspection steps are documented in `frontend/README.md`.
- Developer confirmed manual browser and Postman checks and backend stop/restart/retry recovery. Strict Mode explains the initial cancelled development request; Vite ECONNREFUSED identifies the stopped backend. Focus and reconnect refreshes are disabled; browser checks verified no idle/focus/reconnect requests and preserved manual retry and stale-navigation refresh.
- Types live in `src/types/market.ts`; `getMarketCoins` always requests the first 50 coins. Shared HTTP helper checks covered all five methods, JSON bodies, empty/204 responses, HTTP errors, malformed JSON, cancellation and timeout without real API mutations.
- Test debt: browser and HTTP-helper checks were temporary verification scripts; a persistent frontend regression suite remains to be added when frontend test tooling is introduced.

**CG-004 — Set up tests, secrets and development instructions (M, S)**
- AC: Backend test project runs with `dotnet test`; one genuine assertion passes.
- AC: `.env.example`/user-secrets instructions exist; secrets and local DB passwords are not committed.
- AC: README explains local run steps, health endpoint and test command.

### Milestone B — Market data (Sprint 1)

**CG-005 — Integrate CMC keyless API in .NET (M, M)**
- AC: Typed HttpClient gets top 50 listing from documented CMC keyless URL, asynchronously.
- AC: Provider HTTP status, timeout and malformed JSON can be recognized and surfaced as application errors.
- AC: The external API is called **only** from backend. No CMC call occurs in React.

**CG-006 — Map external models into CryptoGuide DTOs (M, S)**
- AC: Public coin DTO contains `id`, `name`, `symbol`, `rank`, `priceUsd`, `marketCapUsd`, `volume24hUsd`, `change24hPercent`, `lastUpdatedUtc`.
- AC: Missing nullable provider values do not crash mapping, and at least two mapping tests pass.

**CG-007 — Create public market endpoints (M, S)**
- AC: `GET /api/market/coins?limit=50&page=1` returns consistent JSON and validates page/limit boundaries.
- AC: `GET /api/market/coins/{id}` returns coin details; unknown IDs return 404.
- AC: Swagger/OpenAPI shows routes; Postman tests both successful and error responses.

**CG-008 — Build market dashboard UI (M, M)**
- AC: Top 50 coins show rank/name/symbol/price/change/market cap in a responsive table.
- AC: Loading, failure and empty states are distinct; prices formatted consistently; data freshness/source visible.

**Status: Done. Criteria reviewed and developer requested commit/push following Dashboard UI review on 12 December 2026.**

- Mantine presentation uses Table.ScrollContainer, Table, Badge, Paper, layout components, Alert, Loader and Button; Dashboard CSS is removed. Developer keeps the CSS fallback. Dashboard-specific coin/response types live in `src/routes/dashboard/-market.ts`; the separate props file is removed.
- Six-column market table renders 50 fixture coins at 1440, 768, 375 and 320px widths with no page overflow. The table scrolls horizontally by keyboard at narrow widths. Source and oldest provider quote/client retrieval timestamps are visible.
- Sixteen formatting assertions cover USD prices, small/zero/unavailable values, market caps, signed percentage changes and oldest quote selection. Positive/negative changes include signs and color.
- Browser checks cover loading, empty results, initial failure and retry recovery; failed refreshes preserve the previous rows and timestamps. Desktop/mobile screenshots were visually inspected; no browser runtime errors occurred.
- The developer reviewed the displayed Dashboard and 503 UI and requested improvements to error colors, percentage visibility and badge sizing. Final badges are fixed at 104x24 with compact labels and full values available by hover, keyboard focus and screen reader. A prior live request returned HTTP 503 and rendered the controlled error; final table regression checks used 50 fixture coins. No backend changes were made.
- Final regression after type colocation passed at 1440, 768 and 320px: 50 rows, six columns, formatting, fixed badges, source/timestamps, direct reload, no page overflow and keyboard table scrolling; loading, empty, initial failure/retry and failed-refresh data/timestamp retention also passed. TanStack generated exactly seven routes and excluded helper/type files.
- ESLint, Prettier and TypeScript checks passed. No production bundle was generated. Test debt: verification scripts were temporary; a persistent frontend regression suite remains to be added with frontend test tooling.

**CG-009 — Build coin detail screen (M, S)**
- AC: Clicking a dashboard row navigates to `/coins/:id`; details load from CryptoGuide backend.
- AC: Unknown coin shows a clear not-found UI and back navigation.
- AC: Key metrics have novice-friendly definitions/tooltips.

**Status: Done. Developer confirmed manual real-backend normal/error acceptance on 12 December 2026. Implementation committed and pushed in `f147de8`.**

- Dashboard row clicks and keyboard-accessible coin-name links navigate to `/coins/{id}` using the coin ID, including IDs whose rank differs. The generated TanStack route supports direct visits and reloads.
- Details load from the existing CryptoGuide backend endpoint through a dedicated API file and per-coin TanStack Query cache. Shared market contracts and formatting now live outside the Dashboard route. No backend changes were required.
- Responsive Mantine metric cards display price, 24h change, market cap, 24h volume and rank with visible beginner definitions. Source, provider quote time, client retrieval time and Back to market remain available.
- HTTP 404 has a dedicated not-found screen. Invalid route IDs are rejected without requests; service failures, malformed responses, cancellation and retry are handled. Failed refreshes preserve the last successful snapshot and its timestamps.
- Agent browser verification: 83 assertions passed across 1440px and 320px with controlled API fixtures, covering navigation, direct reload, cache reuse, normal/loading/not-found/invalid/error paths, retry and failed-refresh retention. No browser runtime errors occurred; both screenshots were visually inspected. Developer subsequently confirmed manual real-backend normal/error acceptance.
- Final UI review: added a back-arrow icon, removed the redundant detail eyebrow/table caption/scroll instruction, and moved source and learning notes into a single centered gray table footer beside the metric definitions. Browser checks confirmed each note appears once below the table at 1440px and 320px with no horizontal page overflow. The developer reviewed the displayed UI and requested commit/push.
- Final consistency fix: both Dashboard and coin detail use a shared `MarketFooter` component with matching centered gray typography, spacing, definitions, source link and learning note. Coin timestamps remain centered in the detail footer.
- Debugging finding: the initial row handler matched the surrounding scroll region's tabindex and suppressed navigation. Restricting the interactive-element guard to descendants of the clicked row fixed it; the row-click browser assertion passed afterward.
- Frontend production build (including TypeScript), ESLint and Prettier checks passed. Test debt: browser verification scripts are temporary; a persistent frontend regression suite remains to be added. Acceptance steps are documented in `frontend/README.md`.

**CG-010 — Search and sort the market list (S, S)**
- AC: Search by coin name/symbol filters within the clearly defined loaded dataset.
- AC: Clicking any column heading (rank, name, symbol, price, 24h change, market cap) cycles ascending, descending, then default rank order without mutating source data. Name/symbol sort alphabetically. Reset preserves the search.
- AC: Search with zero matches shows a useful empty state.

**Status: Done. Developer confirmed manual search, column-sort/reset and no-match acceptance and requested commit/push on 12 December 2026.**

- Developer-approved scope: sort through column headings with three-click reset. Removed the sort dropdown, Reset view button, dataset-help sentence and Showing X of Y text. The existing top-50 page introduction identifies the loaded market dataset.
- Search matches loaded coin names/symbols case-insensitively with surrounding whitespace trimmed. Search and column sorting make no additional API requests.
- All six headers support mouse and keyboard (Enter/Space), direction arrows, `aria-sort` and accessible next-action labels. Switching columns starts ascending. A third click restores default rank order while preserving the search. Names/symbols sort alphabetically; other columns numerically. Ties use rank/ID, and unavailable selected values sort last.
- Filtering and `toSorted` derive new arrays without mutating cached coins. No matches has a dedicated helpful message and recovers when the search is cleared. Sort headers and the shared centered gray footer remain available. The message stays outside the horizontal scroll area for mobile readability. Empty provider results and service errors remain distinct.
- Active search/sort survives manual refresh; updated snapshots recompute the view, and failed refreshes preserve the previous view and timestamps. Coin detail links still use IDs after filtering/sorting.
- Final automated evidence: all 32 persistent Node tests pass, including sorting frozen source arrays and all six reset cycles. Headless Edge passed 196 fixture-based assertions at 1440px, 768px and 320px with no runtime errors/page overflow; desktop/mobile screenshots were visually inspected. TypeScript/production build, ESLint and Prettier pass. No backend changes were required.
- Test setup finding: putting Node test imports inside the browser-only TypeScript source caused a build failure because Node types were excluded. Moving the tests to `frontend/tests/marketView.test.mjs` kept app types unchanged while testing the real pure helper through Node TypeScript stripping. Run `npm test` with Node.js 22.14+.
- Manual acceptance steps and behavior are documented in `frontend/README.md`. Test debt: persistent browser regression coverage remains to be added; this ticket's browser verification scripts are temporary.

**CG-010 incremental rendering follow-up — Done, 17 December 2026.** The developer confirmed manual acceptance. The dashboard renders ten rows at a time from the full snapshot. Search and sorting use all loaded quotes. Scrolling adds no requests, and manual refresh retains the visible row count. The production build, type checks, lint, formatting, 101 unit and component tests and 28 browser executions passed. With 50 simulated quotes, median return time across seven local production preview visits fell from 61 ms to 27 ms.

### Milestone C — Education (Sprint 2)

**CG-011 — Model and seed lessons/glossary (M, M)**
- AC: At least six lessons: What is crypto?; Blockchain; Bitcoin vs altcoins; Wallets and private keys; Exchanges; Risks and scams.
- AC: At least 15 terms (e.g. market cap, volatility, seed phrase) have concise beginner definitions.
- AC: Lessons/glossary are available through defined API contracts and data are maintained in a reproducible seed source.

**CG-012 — Implement lesson read endpoints (M, S)**
- AC: Guest can list lessons and fetch by slug, with no sign-in required.
- AC: Unknown slug returns 404; lesson content is consistently ordered.

**Status: Done. Acceptance reviewed 3 December 2026.**

| Acceptance criterion | Evidence |
|---|---|
| Guest can list lessons | Public `GET /api/learning/lessons`; developer confirmed six ordered summaries; anonymous endpoint tests verify fields and empty results. |
| Guest can fetch by slug | Public `GET /api/learning/lessons/{slug}`; automated and local HTTP checks verify full Markdown content. |
| Unknown slug returns 404 | Automated PostgreSQL-backed endpoint tests and local HTTP request confirm 404 Problem Details. |
| Consistent ordering | EF query orders by `SortOrder`, then `Id`; tests cover tied sort orders; local checks return the six-lesson curriculum in order. |

Validation: `dotnet test backend.Test/backend.Test.csproj --no-restore` passes all
83 tests, including PostgreSQL Testcontainers integration tests. No frontend
files changed. Persistence tests separately cover real migrations, repeatable
seeding and database isolation. Development startup was checked on both a fresh
schema and repeat startup; row IDs are preserved. Docker Engine was upgraded
to resolve the old API-version mismatch; tests now run without an API override.


**CG-013 — Build learning and glossary pages (M, M)**
- AC: User can browse/read lessons and explanations on desktop/mobile.
- AC: Navigation to the next lesson works; glossary terms are discoverable.

**CG-013.1 — Public glossary API (backend subtask)**
- AC: Guests can fetch all seeded terms alphabetically via `GET /api/learning/glossary`. Each item has `id`, `term` and `definition`.
- AC: Return HTTP 200 with a `data` array, including an empty array when no terms exist. Cover both cases with integration tests and manually verify the seeded response.

**CG-013.1 status — Done, 17 December 2026.** The developer confirmed manual endpoint checks passed. All 126 backend tests passed, including anonymous retrieval of the 25 seeded terms in alphabetical order, the response fields, an empty glossary and OpenAPI registration.

**CG-013 status — Done, 17 December 2026.** The developer confirmed manual acceptance of the learning and glossary pages. Guests can browse and read six lessons on desktop and mobile, navigate between lessons, and search 25 terms in the glossary tab or reader drawer.

All 100 frontend unit and component tests and 26 Playwright executions passed. Production build, type checks, lint and formatting passed. The local API smoke check covered the lesson list, Blockchain, glossary and an unknown slug. The reader previously focused its container on load, triggering a blue focus outline. Removing the forced focus kept scroll-to-top behavior and preserved keyboard focus styles.

**CG-014 — Implement quiz API (M, M)**
- AC: At least one quiz with five questions; server grades answers and returns score + educational explanations.
- AC: Client cannot set its own score; missing/invalid answers receive validation errors.

**Status: Done. Developer acceptance confirmed 4 December 2026.**
See section 9 for implementation and verification evidence.

**CG-014.1 - Build quiz frontend (M, M)**

**Status: Done. Developer confirmed manual acceptance on 18 December 2026.**
Depends on CG-013 and CG-014. Manual checks are in frontend/README.md.

- AC-01. Guests can open Quiz from Learn or the final lesson and see the title, question count and Start quiz button.
- AC-02. Show one API question at a time with progress, one choice, Previous and Next. Keep answers editable across steps.
- AC-03. Submit complete answers once per request. Only the server grades them.
- AC-04. Show score, percentage, each selection, correct answer and explanation. Use text, icons and colour for feedback.
- AC-05. Retry clears answers and results. Users can return to lessons.
- AC-06. Show loading, validation and retry states. Keep answers on submission failure.
- AC-07. Use Mantine, accessible labels, visible keyboard focus and responsive layouts.
- AC-08. Cover answers, navigation, submission, recovery and results with unit, component and desktop/mobile browser tests. Run build, type, lint and formatting checks.

Attempts stay in memory. Saved progress belongs to CG-018.

All 107 unit and component tests and 30 desktop/mobile browser executions passed.
Production build, type checks, lint and formatting passed. A live API check
confirmed that retrying after an offline submission returned all five explanations.
The original radio label excluded the card padding. Making the whole card a
label fixed this. Browser tests click the padding and verify navigation across
all six lessons, including the final lesson's quiz link.

### Milestone D — Accounts and progress (Sprint 3)

**CG-015 — Set up local PostgreSQL and EF migrations (M, M)**
- AC: PostgreSQL starts via Docker Compose and app connects using local secrets/config.
- AC: A migration creates initial persistent tables; restarting containers preserves saved data in a named volume.

**CG-016 — Implement account authentication (M, L)**
- AC: Register, login, logout and current-user flows work using ASP.NET Core Identity.
- AC: Passwords are never stored as plaintext; duplicate email and wrong password are handled safely.
- AC: State-changing cookie-auth requests have appropriate antiforgery protections; protected route returns 401 to guests.
- AC: Optional `rememberMe` defaults to false. Only true persists the cookie. The configured ticket lifetime is fixed at 7 days by default, configurable from 7 to 14 days. Activity cannot extend it.
- AC: Test account persistence, duplicate and invalid registration, sign-in failures, cookies, expiry, logout, guest access and antiforgery. Provide repeatable HTTP requests.

**Done, 18 December 2026.** The developer confirmed manual acceptance in Postman.
All 136 backend tests passed, including 10 account cases with isolated PostgreSQL databases. The account tests also passed with a 14-day lifetime. A separate Chromium check covered guest access, missing antiforgery token, registration, duplicate registration, both login modes, profile and logout.

Newman ran all 17 requests in `docs/api/Auth.postman_collection.json` with 25 passing assertions. See also `docs/api/Auth.http` and `backend/README.md`. Identity supports future external login associations. Provider setup remains outside CG-016.

**CG-017 — Build account screens and session handling (M, M)**
- AC: Include an unchecked Remember me checkbox on the Mantine login form, send its value, restore the session through `GET /api/me` and handle expiry and logout in both modes.
- AC: React register/login/logout flows work and display form errors without leaking internal details.
- AC: Reload preserves appropriate authenticated session; guest navigation remains usable.

**Done, 19 December 2026.** The developer accepted registration and field errors, both Remember me modes, reload, logout, expiry and guest navigation. The account screen uses the existing Identity API and refreshes the session through `GET /api/me`.

The frontend build, lint and type checks passed. All 113 unit and component tests passed on rerun after a glossary timing failure. All 42 browser scenarios passed, with 12 account scenarios rerun after the final email hint. A separate Chromium check against the API and disposable PostgreSQL verified registration, duplicate email, invalid login, both cookie modes, reload and logout. See [manual checks](../frontend/README.md#accounts-cg-017).

Registration previously collapsed field validation into a generic 400 message. The form now shows field errors and checks each password requirement while typing. Keep the frontend rules aligned with Identity when changing its policy.

**CG-017.1 — Polish the app header and loading states (S, S)**

Depends on CG-017. **Done, 19 December 2026.** The developer confirmed manual acceptance. All 26 navigation and account browser checks passed again after the final Mantine contrast adjustment. Manual checks are in [the frontend guide](../frontend/README.md#loading-and-navigation-checks-cg-0171).

- AC: Place Sign in or the account icon at the right edge of the header content. Use a keyboard-accessible drawer on narrow screens. Keep the stable scrollbar gutter across pages. Open login and registration in a portal over the current page and retain its state on dismissal or successful login.
- AC: Show accessible skeletons immediately for initial market, coin, learning and session requests. Respect reduced motion, keep cached data visible and preserve error recovery.
- AC: Preserve ten-row batches, full-snapshot search and sorting, and reuse of market data when returning from coin details.

The production build, lint, test type checks, 113 unit/component tests and 48 browser scenarios passed. A separate Chromium test against the API and disposable PostgreSQL verified portal registration, login failure, successful login preserving a glossary search, and logout. In a local Chromium comparison before the portal and gutter revision using 50 simulated quotes and 33 cached returns per build, the median time from clicking Back to market to inserting rows was 13.2 ms before and 14.4 ms after. The 90th percentile was 19.9 ms before and 18.8 ms after. Each session requested the market snapshot once.

**CG-018 — Persist learning progress (M, M)**
- AC: Signed-in user can complete a lesson/quiz and see progress after logout/login.
- AC: Duplicate completions do not create duplicate rows; one user cannot read/change another user's progress.

**Done, 20 December 2026.** The developer confirmed manual acceptance. Signed-in readers explicitly complete lessons. Any valid graded quiz submission counts, including a zero score. Only the first completion time is stored per account and item. Guests can practise without saving.

The backend suite passed 138 tests, including concurrent retries, two-account isolation, antiforgery and re-login against disposable PostgreSQL. EF reported no pending model changes. The frontend build, test type checks, lint, 115 unit/component tests and 50 browser checks passed. A separate Chromium run against the API and disposable PostgreSQL verified both completions, a fresh second account and restoration after signing back in. The navigation test now supplies its own lesson fixture because visiting Learn previously sent a request to an unavailable local API. See [manual checks](../frontend/README.md#saved-learning-progress-cg-018) and [API examples](api/Learning.http).

### Milestone E — Watchlists and sentiment (Sprint 4)

**CG-019 — Persist default watchlist (M, S)**
- AC: Each newly registered user can own one default watchlist; watchlist ownership enforced in queries.
- AC: Unique `(WatchlistId, CmcCoinId)` index prevents duplicate coins.

**Done, 20 December 2026.** The developer confirmed manual acceptance. Registration saves the account and its empty **My Watchlist** together. The migration provisions existing accounts. The default lookup uses the signed-in owner's ID. PostgreSQL enforces one default per owner and one occurrence of each coin per list.

All 142 backend tests passed, including registration rollback, owner isolation, both unique indexes, cascade deletion and migration backfill. EF reported no pending model changes. A separate local API and disposable PostgreSQL check verified two registrations (201), duplicate email (400) and the [manual SQL checks](../backend/README.md#default-watchlists-cg-019).

**CG-020 — Add/remove watchlist coins via API (M, M)**
- AC: Free user can add/remove up to 10 unique coin IDs; invalid or over-limit additions fail with meaningful 4xx responses.
- AC: Another user's watchlist cannot be modified by guessing its identifier.

**Done, 20 December 2026.** The developer confirmed manual acceptance. The signed-in watchlist API reads the default list and supports adding and removing CMC coin IDs. Additions verify the coin before locking the owned list. A separate query rechecks duplicates and the ten-coin limit after acquiring the lock at Read Committed isolation.

All 149 backend tests passed against the test fixtures, including seven watchlist API cases with disposable PostgreSQL and a fake provider. Both last-slot races also passed on a separate rerun. EF reported no pending model changes. See [manual requests](api/Watchlists.http) and the [API guide](../backend/README.md#watchlist-api-cg-020).

**CG-021 — Build watchlist UI (M, M)**
- AC: From a coin page user can save/unsave the coin; Watchlist page lists current quotes.
- AC: Sign-in needed and watchlist-full states are clearly shown; saved items persist across sessions.

**Done, 20 December 2026.** The developer confirmed [manual acceptance](../frontend/README.md#watchlist-cg-021). Coin pages support saving and removal. The watchlist displays quotes, capacity, sign-in prompts and retry controls. Each account loads its saved list from the API.

All 122 frontend tests and 52 browser checks passed. A separate browser check verified login, reload and removal against the API and disposable PostgreSQL with a seeded item and simulated quote. Matching foreground and background colors hid labels, and the longer removal label pushed Refresh price onto a second row on mobile. Browser tests now check rendered colors and button positions before and after saving.

**CG-022 — Integrate Alternative.me sentiment endpoint (S, S)**
- AC: Backend returns score, classification and timestamp from `GET https://api.alternative.me/fng/`.
- AC: Unavailable provider leads to controlled missing-data response, not a failed dashboard.

**Done, 21 December 2026.** The developer confirmed [manual acceptance](../backend/README.md#manual-checks).
Public `GET /api/market/sentiment` returns the score, classification and UTC timestamp.
Provider failures return HTTP 200 with `isAvailable: false` and null reading fields.
Valid readings are cached for one hour. HTTP 429 pauses outbound requests.

All 203 backend tests passed. The [Postman collection](api/Sentiment.postman_collection.json)
passed ten assertions across a live reading and a simulated outage. A missing integer
could default to a valid zero score. Nullable fields and mapper tests distinguish
the two, and an endpoint test verifies that a missing score does not prevent recovery.

**CG-023 — Render sentiment education card (S, S)**
- AC: Dashboard shows 0–100 score, label and simple explanation of fear/greed.
- AC: The words “Source: Alternative.me” appear immediately next to the displayed value; missing data is explained.

**Done.** The dashboard card loads separately from prices and includes a labelled
gauge, classification, source link and UTC timestamp. All 130 frontend tests and
56 browser checks passed with simulated responses. The developer confirmed [manual acceptance](../frontend/README.md#dashboard-sentiment-cg-023).

### Milestone F — Virtual portfolio (Sprint 5)

**CG-024 — Model virtual portfolio and transactions (M, M)**
- AC: Migration defines user-owned portfolio and transaction rows using precise decimal quantities/prices and UTC timestamp.
- AC: Data model records BUY and SELL with references to stable CMC coin IDs.

**Done, 22 December 2026.** The AddVirtualPortfolios migration supports one USD portfolio per user and a history of trades. All 229 backend tests passed, including PostgreSQL round trips, constraints and downgrade/reapply. EF reported no pending model changes. The developer confirmed [manual acceptance](Local_PostgreSQL.md#virtual-portfolio-cg-024).

**CG-025 — Implement virtual buy/sell business rules (M, L)**
- AC: Valid virtual BUY adds quantity; valid SELL reduces quantity; selling more than owned is rejected.
- AC: Zero/negative amounts, unknown coins and cross-user modifications are rejected.
- AC: Add tests for buy, partial sell, full sell, oversell and user ownership; concurrent conflicting sells cannot make holdings negative.

**Done, 22 December 2026.** Signed-in users can submit virtual trades through
`POST /api/portfolio/transactions`. PostgreSQL serializes trades per portfolio.
All 234 backend tests passed, including concurrent buys, conflicting sells and
account isolation. The [Postman collection](api/Portfolio.postman_collection.json)
passed 46 assertions across 28 requests with simulated quotes and isolated PostgreSQL.
The developer confirmed [manual acceptance](../backend/README.md#virtual-trades-cg-025).

**CG-026 — Calculate basic current portfolio view (M, M)**
- AC: For each open holding, return coin, quantity, current CMC price in USD, weighted-average buy price in USD, current value (quantity × current price), unrealised P/L percentage and quote timestamp.
- AC: Process each coin's trades in UTC order, breaking ties by transaction ID. On BUY, average = (previous quantity × previous average + purchased quantity × purchase price) / new quantity. Partial SELL preserves the average. A full sale closes the position and a later purchase starts a new average.
- AC: Unrealised P/L % = (current price − average buy price) / average buy price × 100. Round only for display. Test gains, losses, break-even, unequal purchase sizes, partial sales and reopening.
- AC: Without a quote, keep quantity and average buy price available. Mark current price, current value and P/L unavailable.

**Done, 22 December 2026.** The signed-in portfolio read returns open positions,
weighted-average prices and unrealised P/L. Missing quotes leave recorded quantities
and averages visible. All 242 backend tests passed in Release. The updated
[Portfolio collection](api/Portfolio.postman_collection.json) passed 76 assertions
across 37 requests with simulated quotes and isolated PostgreSQL.
The developer confirmed [manual acceptance](../backend/README.md#portfolio-holdings-cg-026).

**CG-027 — Build portfolio dashboard UI (M, M)**
- AC: All signed-in users see a holdings table with coin, quantity, current price, average buy price, current value and unrealised P/L %. Show USD amounts and clearly distinguish gains (+), losses (−), break-even (0%) and unavailable quotes without relying on colour alone.
- AC: Show transaction history separately, including closed positions.
- AC: Persistent “Virtual portfolio — no real assets or orders” wording is visible.

**Done, 22 December 2026.** The responsive portfolio page shows open holdings
and reads private transaction history independently of live prices. Trade-time
names and symbols remain visible after a full sale. All 245 backend
tests, frontend unit and component tests, type checks, lint, production build and
58 browser checks passed. The [Portfolio collection](api/Portfolio.postman_collection.json)
passed 84 assertions across 42 requests with isolated PostgreSQL and simulated quotes.
The developer confirmed [manual acceptance](../frontend/README.md#portfolio-dashboard-cg-027).

**CG-028 — Build simulated trade form (M, M)**
- AC: Signed-in user can submit buy/sell quantities, sees reference quote and confirmation, and updated holdings.
- AC: Validation errors do not discard typed inputs unnecessarily; invalid double-submits are guarded.

**Done, 22 December 2026.** Signed-in users can buy and sell from coin details
and holdings. The form shows the reference quote, estimated total and confirmed
trade, retains input on errors and prevents repeated submissions while pending.
All 246 backend tests, 137 frontend tests and 60 browser checks passed with
simulated market responses. Lint, type checks and the production build passed.
The developer confirmed [manual acceptance](../frontend/README.md#simulated-trades-cg-028).

### Milestone G — Stripe and Premium (Sprint 6)

**CG-029 — Configure Stripe sandbox and product (M, S)**
- AC: Stripe test-mode Product/recurring Price are configured; IDs and secrets stored outside Git.
- AC: Local README documents use of Stripe CLI/test account and unequivocally forbids live keys for v1.

**Done, 23 December 2026.** The developer confirmed CLI retrieval of the
sandbox product and recurring USD 4.99 monthly price. Development reads the
ignored root `.env`. All 258 backend tests passed with fake Stripe settings.
The developer confirmed the [manual startup checks](../README.md#stripe-sandbox-cg-029),
including rejection of an empty configuration. Previously, leaving all three
fields blank bypassed validation. Startup now requires all three settings.

**CG-030 — Implement Checkout Session initiation (M, M)**
- AC: Authorized backend endpoint creates a Stripe-hosted subscription Checkout Session for configured Price and logged-in user.
- AC: User is redirected to Stripe hosted Checkout; no credit card data touches our API.
- AC: Request does not allow arbitrary user IDs, price IDs or amounts; repeated creation attempts are handled deliberately.

**Done, 23 December 2026.** The developer confirmed the [manual Checkout checks](../README.md#hosted-premium-checkout-cg-030),
including cancellation, repeat attempts, input rejection and successful sandbox
payment. The active USD 4.99 monthly subscription had the correct userId metadata.
The return URL grants no Premium access. Session reuse is process-local.
All 273 backend and 140 frontend tests passed. Both builds, lint and type checks passed.

**CG-031 — Verify and persist Stripe subscription webhooks (M, L)**
- AC: Backend verifies webhook signature against raw request body and returns 4xx for invalid signatures.
- AC: Handles `invoice.paid`, `invoice.payment_failed`, `customer.subscription.updated`, `customer.subscription.deleted` and relevant initial events.
- AC: Subscription state is saved against correct user; Checkout redirect alone never unlocks Premium.

**Done, 23 December 2026.** The developer confirmed the
[sandbox webhook and repurchase checks](../README.md#stripe-webhooks-cg-031).
The original Checkout cache blocked repurchase after cancellation because
the session stayed complete. PostgreSQL now tracks the latest attempt and
the subscription history across restarts. A confirmed cancellation allows
repurchase without a restart. All 290 backend and 141 frontend tests passed,
including regression coverage for delayed and duplicate events. Both builds,
frontend type checks and lint passed.

**CG-032 — Create server-side Premium entitlements (M, M)**
- AC: Server decides from trusted subscription state whether user is Premium and exposes an entitlement endpoint.
- AC: Premium-only endpoints are denied to guests and Free users, even if React requests them directly.
- AC: Inactive/cancelled or failed subscription status follows explicitly documented access rules.

**Done, 23 December 2026.** The developer confirmed the
[Postman and Stripe sandbox checks](../README.md#premium-entitlements-cg-032).
The authenticated endpoint and Premium policy share the documented
[access rules](../backend/README.md#premium-entitlements-cg-032). An unpaid
Checkout session explained the initial 403. Access requires a synchronized
active subscription. All 291 backend tests passed in Release, including
ownership, expiry and same-session changes through signed webhook fixtures.
Frontend type checks, production build and lint passed.

**CG-033 — Implement Premium features (M, L)**
- AC: Premium user can have up to 5 watchlists, each up to 50 coins; Free user remains capped at one/10.
- AC: Premium portfolio analytics show allocation percentages, total cost basis and unrealised P/L in USD using CG-026 averages. Average buy price and P/L percentage remain available to free users.
- AC: Premium CSV export contains only authenticated user's simulated transactions; Free user receives 403.

**Done, 24 December 2026.** The developer confirmed the full
[Postman collection](api/PremiumFeatures.postman_collection.json) passed manually.
The initial 401 responses followed a failed login or logout. The collection now
separates existing-account login from sandbox signup and checks Premium access
before feature requests. All 296 Release backend tests passed, including concurrent
watchlist limits, downgrade and reactivation, analytics and owner-only CSV export.
Frontend type checks and production build passed. See the
[API guide](../backend/README.md#premium-features-cg-033).

**CG-034 — Build Premium page and entitlement-driven UI (M, M)**
- AC: Free/Premium comparison, upgrade CTA, success/cancel pages and entitlement UI work in Stripe sandbox.
- AC: Loading or stale subscription state does not flash unauthorized Premium functionality.

Deliver CG-034 one subtask per branch, starting from updated main. Each includes
focused automated tests, manual acceptance and documentation. CG-029 through
CG-033 provide the billing and Premium APIs.

**CG-034.1 — Integrate entitlements and redesign the Premium page (M, M)**
- Branch `feature/CG-034.1-premium-page`. Depends on CG-030 and CG-032.
- AC: Compare Free and Premium on desktop and mobile. Guests can sign in and Free users can start sandbox Checkout. Keep the cancellation message and show the verified plan without a Checkout disclaimer on success.
- AC: Confirmed subscribers see their current plan and renewal or scheduled end date. Pending, stale, failed and previous-account checks cannot show Premium access. Failures offer retry.

**Developer acceptance confirmed, 27 December 2026.** The developer manually
tested and approved CG-034.1 for merge. A plan refresh could unmount the
Checkout button and interrupt a pending redirect. The button now stays
mounted for the same account, with a regression test covering that refresh.
Continue with CG-034.2 after merge.

**CG-034.2 — Handle Checkout success and cancellation (M, S)**
- Branch `feature/CG-034.2-checkout-return`. Depends on CG-034.1 and CG-031.
- AC: On success, check entitlements immediately. While awaiting confirmation show a spinner, recheck every two seconds for up to 30 seconds, then offer manual retry. Support either webhook ordering and recover from errors.
- AC: Cancellation preserves the existing plan. Neither return URL grants access or initiates another Checkout.

**CG-034.3 — Add a Premium account icon (M, S)**
- Branch `feature/CG-034.3-premium-account-icon`. Depends on CG-034.1.
- AC: Show a distinct golden crown only for confirmed Premium accounts. Preserve the Free user icon, keyboard access, accessible labels and account navigation. Update on plan and account changes.

**CG-034.4 — Implement Premium watchlist management (M, M)**
- Branch `feature/CG-034.4-premium-watchlists`. Depends on CG-034.1 and CG-033.
- AC: Create and select lists, add and remove coins on the intended list and handle server limits and access errors. Free allows one list of ten, Premium five lists of 50 each.
- AC: On downgrade hide additional lists without deleting them. Preserve default-list removals and enforce the Free addition limit.

**CG-034.5 — Display Premium portfolio analytics (M, M)**
- Branch `feature/CG-034.5-portfolio-analytics`. Depends on CG-034.1 and CG-033.
- AC: Show confirmed subscribers allocation, cost basis and unrealised USD P/L from the API. Distinguish missing values from zero and keep the layout readable on mobile.
- AC: Remove Premium metrics on downgrade. Keep average buy price and P/L percentage available to Free users.

**CG-034.6 — Export simulated transactions as CSV (M, S)**
- Branch `feature/CG-034.6-csv-export`. Depends on CG-034.1 and CG-033.
- AC: Confirmed subscribers can download only their own transactions. Show progress and prevent duplicate downloads.
- AC: Handle expired sessions, forbidden requests and network errors without saving an error response as a CSV. Allow recovery.

**CG-034.7 — Prevent Premium UI flicker and reduce entitlement requests (S, M)**
- Status: Backlog. Depends on CG-032, CG-034.1, CG-034.2 and CG-034.3.
- The crown can briefly switch to the Free icon and the plan comparison can disappear while the same account refreshes its session or entitlements. Keep display continuity separate from authorization.
- AC: Load entitlements on sign-in and browser reload. A reload after a server-confirmed downgrade shows Free. Avoid routine minute-by-minute entitlement polling and redundant checks on navigation, focus, reconnect or same-account session refresh. Preserve session validation and bounded Checkout confirmation and retry.
- AC: Keep the same account's last verified, unexpired crown and plan display stable during background checks. Do not treat query staleness alone as a downgrade. Never carry Premium across logout, session loss or account switches. Ignore late responses from the previous account.
- AC: Keep Premium actions server-authorized. On a Premium access denial, hide affected features and refresh entitlements once if the response lacks the current plan. Handle session expiry separately. Never replay a rejected action automatically or infer a downgrade from an unrelated error.
- AC: Remove Premium on confirmed downgrade or known expiry. Recheck at the period boundary to detect renewal. Preserve Free functionality and offer retry on verification failure. Cached display state and Checkout URLs cannot unlock protected data or actions.
- AC: Use delayed fixtures, fake timers and desktop/mobile browser tests to verify request counts and unchanged icon and plan display throughout same-account refreshes. Cover reload, denial, expiry, renewal, account changes and Checkout timeout. Document manual checks using the Network panel.

**CG-035 — Integrate Stripe Customer Portal (S, M)**
- AC: Authenticated user can launch hosted portal only for their own Stripe Customer.
- AC: Cancellation/update in sandbox is reflected after webhook processing; a billing error leaves basic app available.

**CG-036 — Test negative and duplicate billing scenarios (M, M)**
- AC: Simulated payment success, failure, cancel and duplicate/reordered webhooks have repeatable test evidence.
- AC: Duplicate webhook ID does not repeat business side effects; unverified webhook cannot grant Premium.

### Milestone H — Resilience and quotas (Sprint 7)

**CG-037 — Add operational market response caching (S, M)**

**Approved for merge, 21 December 2026.** The developer found that opening
a coin from a cached dashboard could still hit a provider rate limit. Fresh
listings now populate individual quotes with the same expiration. CG-023 uses this market data alongside the independent sentiment request.

All 225 backend tests, 121 frontend tests and 52 browser checks passed.
The [Postman collection](api/MarketCache.postman_collection.json) verified
listing-to-detail reuse and cooldowns with simulated provider responses.
The live CoinMarketCap check encountered HTTP 429.

- AC: Cache validated CoinMarketCap listings by page and limit and details by ID for five minutes per API process. Share quotes across users and watchlist reads. Respect provider terms.
- AC: Populate the detail cache from each fresh listing using the listing's expiration. Preserve newer individual quotes. Listed coins remain available during cooldown until expiry. Uncached IDs still use the detail endpoint.
- AC: Use one shared provider cache with configurable expiration times and independent cooldowns. Alternative.me readings retain their one-hour lifetime.
- AC: Expose cache hits, misses and remaining seconds through `X-Cache` and `X-Cache-Expires-In` on cacheable market and sentiment responses. Preserve JSON contracts.
- AC: Concurrent requests for the same key share one fetch. Cache hits do not extend expiry. Fetch on the next miss, without polling or stale fallback. Preserve quote timestamps.
- AC: Exclude missing, zero and negative IDs. Do not cache failures, unusable results or missing coins.
- AC: On HTTP 429, respect `Retry-After` across endpoints, defaulting to 60 seconds. Serve valid hits during cooldown and return 503 on misses. Preserve 502 and 504 for provider failures and timeouts. Automatic retries remain in CG-038.
- AC: Dashboard, coin details and watchlist request prices on entry. Remove manual price refresh buttons, keep error retries and show quote times.
- AC: Test expiration, cache keys, concurrency, failures, recovery, cancellation and navigation. Provide Postman checks.

**CG-038 — Implement bounded timeouts and retry policy (S, M)**
- AC: Market outbound GET has explicit total/attempt timeout and jittered backoff for transient failures.
- AC: `429` respects `Retry-After` where present and bounded retries; routine 400/401 errors are not retried.
- AC: Tests with fake HttpMessageHandler verify requests and retry limits.

**CG-039 — Implement circuit breaker and graceful fallback (S, M)**
- AC: Repeated simulated 5xx/timeout failures open a circuit that avoids additional provider calls temporarily.
- AC: Last permitted cached market data shown with stale indication; with no cache, UI displays helpful failure.
- AC: Learning, sign-in and portfolio transaction history remain available when market data is down.

**CG-039.1 — Implement the CoinMarketCap circuit breaker (S, S)**
- Status: Done. Developer confirmed manual acceptance on 31 December 2026. Merged in `4ef3a09`. Depends on CG-037 and CG-038.
- AC: Repeated 5xx or timeout failures open one circuit for listings and quotes per API process. Count each failed operation once after retries, even when readers share a fetch.
- AC: While open, serve fresh cache hits and return 503 with Retry-After on misses without new provider calls. Preserve independent 429 cooldowns and exclude caller cancellation and routine 4xx errors from the failure count.
- AC: Allow one recovery probe after the break. Success restores normal requests and another eligible failure restarts the break. Verify call counts, concurrency and recovery with a fake handler and clock.

**CG-039.2 — Return permitted stale market data for display (S, S)**
- Status: Done. Developer confirmed manual acceptance on 31 December 2026. Merged in `ac04a54`. Depends on CG-039.1.
- AC: Retain validated listings and quotes in memory for a bounded, permitted period after freshness expires. On eligible outages, return matching retained data with explicit stale metadata and original quote timestamps. Reads never extend retention.
- AC: Preserve existing errors when no eligible data remains. Test expiry, recovery and listing-to-detail reuse. Keep sentiment independent.
- AC: Restrict fallback to display reads. Prove expired quotes cannot price simulated trades, validate watchlist additions or silently enter current portfolio valuations.

**CG-039.3 — Show stale prices and protect simulated trading in the UI (S, S)**
- Status: Done. Developer confirmed manual acceptance on 31 December 2026. Merged in `35bda18`. Depends on CG-039.2.
- AC: Dashboard, coin details and watchlists identify stale prices and quote times, including mixed watchlist results. Show a helpful error when no data is available.
- AC: Disable simulated trading on stale quotes. Verify retry restores fresh prices, clears warnings and restores eligible actions.

**CG-039.4 — Verify independent features during market outages (S, S)**
- Status: Done. Developer confirmed manual acceptance on 31 December 2026. Depends on CG-039.3.
- Verification: 354 backend tests, 217 frontend tests and 78 browser checks passed. The retained-price browser scenario now supplies portfolio and history responses during the outage and after recovery.
- AC: During a simulated sustained CoinMarketCap outage, demonstrate learning, sign-in and access to the signed-in user's recorded transaction history.
- AC: Verify unavailable valuations do not appear as zero or hide positions. Cover outage and recovery with automated tests and document repeatable manual checks.

**CG-040 — Add API quota and provider observability (S, S)**
- AC: Logs/metrics report outbound requests, duration, 429s, failures and cache hit/miss without logging keys or user secrets.
- AC: Configured refresh and usage guardrails are documented; a basic quota-exceeded state is testable.

**CG-041 — Harden billing idempotency and recovery (M, M)**
- AC: Checkout creation uses appropriate idempotency where applicable; webhook event IDs have DB uniqueness protection.
- AC: Out-of-order subscription events cannot incorrectly leave a cancelled user Premium; authoritative Stripe status can be reconciled when necessary.
- AC: Transient Stripe failures do not corrupt entitlements or remove unrelated Free app access.

**CG-041.1 — Reconcile Stripe subscriptions after missed webhooks (M, M)**
- Status: Backlog. Depends on CG-031 and CG-032. Covers missed deliveries under CG-041.
- A cancellation while the API or local listener is offline can leave a stored subscription active. Rechecking local entitlements alone cannot repair it.
- AC: After service resumes, automatically reconcile known subscriptions against Stripe sandbox within a documented time bound, even if no further webhook arrives. Keep normal entitlement reads local and bound provider traffic.
- AC: Verify subscription, customer, account and configured product/price before applying changes. Immediate cancellation removes that subscription's access. Scheduled cancellation retains access until expiry. Preserve other valid subscriptions and account isolation.
- AC: Reuse the webhook synchronization rules. Repeat runs and concurrent, duplicate or late webhooks converge on current Stripe state without duplicate effects. Never create or cancel a Stripe subscription during recovery.
- AC: On timeouts, rate limits, invalid responses or ownership mismatches, preserve verified state and enforce expiry. Keep Free features available, bound retries and expose unresolved failures without secrets or personal data.
- AC: Use fake Stripe responses and PostgreSQL tests to reproduce missed cancellation, recovery, races and failure paths. Document how to verify recovery and diagnose a stale entitlement without editing database rows.

**CG-042 — Conduct failure-injection exercise (S, M)**
- AC: Simulate no internet, 429, 500, timeout, corrupted JSON, Stripe webhook replay and DB interruption.
- AC: Record observed API response, frontend message, logs and whether core features remain operational; fix at least two uncovered defects.

### Milestone I — Quality and release readiness (Sprint 8)

**CG-043 — Add API integration tests (M, M)**
- AC: Tests cover guest routes, authentication/ownership, watchlist limits, virtual sells and Premium authorization.
- AC: Repeatable test setup creates/cleans database state; tests do not require billable external API calls.

**CG-044 — Add frontend behavior tests and accessibility checks (S, M)**
- AC: Tests cover loading/error/empty/normal market states and at least one watchlist and portfolio interaction.
- AC: Keyboard navigation, form labels, table responsiveness and focus indication are manually checked.

**CG-045 — Final documentation, security review and demo (M, M)**
- AC: README explains setup, app architecture, API providers, usage/licensing limits, Stripe sandbox, migrations and tests.
- AC: Fresh-machine setup steps are verified; secrets scanning and basic input/authorization review find no critical issues.
- AC: Demo path: guest market → learn → register → watchlist → simulated trade → test subscription → Premium feature → graceful API outage.

### Later optional backlog (not included in v1 completion)

**CG-046 — Validate compliant chart source (C, M)**: Document a truly free licensed BTC/ETH history source, prove endpoint works, then design a time-series DTO.

**CG-047 — Implement supported charts (C, M)**: Show 7d/30d charts with stated source/freshness and correct empty/error states.

**CG-048 — Add USD/EUR preference (C, M)**: Conversion is consistent across market, portfolio and saved transactions; quota usage remains controlled.

**CG-049 — Expand learning paths (C, M)**: Add DeFi/tokenomics content, reliable glossary definitions, quizzes and completion progress.

**CG-050 — Explore user alerts (C, L)**: Design scheduled checks, notification delivery, deduplication, opt-out and free-tier cost first; build only if feasible.

## 7. Definition of Done (DoD)

A ticket is **Done** only when:
1. All ticket acceptance criteria are demonstrated manually (normal and error paths).
2. Appropriate automated test exists for significant behavior, or test debt is explicitly documented.
3. Backend builds and frontend typecheck/build succeed (where applicable).
4. No credentials are committed; validation and user ownership are respected.
5. Changes are committed with an explanatory message; README/docs updated where behavior changed.
6. Developer can explain the cause of at least one failure/debugging investigation encountered during the task.

**Suggested status workflow:** Backlog → Ready → In Progress → Review → Done (and Blocked when needed). **WIP limit:** one feature ticket at a time. Start each feature or backlog task on its own branch from updated `main` before editing. Follow the [branch, review and merge workflow](Conventional_Commits.md#branch-workflow).

## 8. The teaching / leadership agreement

- Tech Lead assigns the **next single ticket**, its scope, AC, suggested concepts to research and testing expectations.
- Developer designs and writes all implementation by hand; asks questions, shares errors and code snippets for review.
- Tech Lead does not hand over a full implementation unless explicitly requested. Prefer probing questions, debugging strategy and small focused hints.
- At review, developer demonstrates behavior, tests and what was learned. If AC fail, the ticket goes back to In Progress with specific feedback.
- New features enter Backlog and receive MoSCoW priority and dependencies before being implemented.

### Debugging practice per ticket
- Reproduce: exact steps, inputs and expected vs actual result.
- Inspect: browser Network/Console, breakpoint or debugger, server logs, relevant request/status/body.
- Hypothesize: state the likely fault and one experiment that can disprove it.
- Fix: implement smallest justified change, rerun failing case and regression tests.
- Reflect: one-sentence root cause and preventive test.

## 9. Current backend assignment: CG-014

**Status: Done. Developer acceptance confirmed 4 December 2026.**
**Previous backend ticket:** CG-012 is complete; see its acceptance evidence above.
CG-013 is a frontend ticket. CG-015's PostgreSQL and migration foundation is
already implemented.

**Goal:** Add a quiz API that grades answers on the server and returns educational
feedback, following the existing Learning controller/service/contracts structure.

**Acceptance criteria:**
1. At least one quiz with five questions.
2. Server grades submitted answers and returns a score and educational explanations.
3. The client cannot set its own score.
4. Missing or invalid answers return validation errors.

**Backlog route:** `POST /api/learning/quizzes/{quizId}/submissions`.

**Implementation:** Plain quiz/question/option entities follow the existing
Learning structure. An EF migration adds their tables; the embedded
`quizzes.json` seeds a five-question `crypto-basics` quiz with repeatable IDs.
`GET /api/learning/quizzes/{slug}` exposes ordered questions/options without the
answer key. Submissions are validated against the loaded quiz and graded by a
pure helper. Results return correct-answer count, total questions and educational
feedback. Attempts are not persisted; progress remains CG-018.

**Agent validation, 4 December 2026:** All 124 backend tests pass, including
PostgreSQL-backed quiz reads/submissions, missing/invalid/duplicate answers,
unknown quizzes, answer-key exclusion and client-supplied score rejection.
Local HTTP checks returned 200 for quiz reads, 2/5 for a mixed submission, 5/5
for correct answers, 400 for empty answers and 404 for an unknown quiz.
The local development migration and seed startup also succeeded.
The final build passes without warnings. Additional tests verify readable
question-specific validation errors independently of submission order.

**Developer acceptance:** The developer manually exercised the quiz API,
confirmed the feature works, reviewed the validation response improvements,
and accepted the ticket for commit and push. Repeatable manual requests remain
in `docs/api/Learning.http`.

**Verification expectations:** Unit tests for grading and validation; PostgreSQL
integration tests for the submission endpoint covering correct, incorrect,
missing and invalid answers and unknown quizzes; manual success and error checks.
Continue one backend ticket at a time under the teaching agreement above.

## 10. Frontend regression testing follow-up

**Implemented 12 December 2026 following the developer's request for explicit, readable persistent tests.**

- Added separate scenario files for dashboard states/refresh/table integration, coin details, navigation, HTTP handling, API contracts, formatting and market search/sort. Scenario names describe user outcomes; Arrange / Act / Assert comments separate nontrivial test steps. The old compact Node search/sort file is replaced by readable Vitest scenarios with named coin fixtures.
- Added persistent Playwright journeys for dashboard-to-coin/back, direct reload, unknown coin/page recovery, keyboard sorting, seven navigation destinations, skip-link focus, mobile keyboard table scrolling and viewport fit. All browser scenarios also check for uncaught runtime errors. API-only fixtures avoid backend/provider calls.
- Verification: 91 unit/component tests in seven files and ten browser scenarios at desktop/mobile widths (20 executions) passed. Application build/TypeScript, separate test TypeScript, ESLint and formatting passed. Compatible development-dependency fixes left npm audit reporting zero vulnerabilities.
- Final coverage review added successful coin refresh, pending coin switches, unavailable quote timestamps, shared-footer consistency and percentage-tooltip interaction. Developer confirmed manual frontend checks were all good on 12 December 2026. A parallel-run lint race was resolved by excluding generated Playwright reports from lint/format scans.
- Replaces the previously documented lack of persistent coverage for the implemented frontend flows in CG-002, CG-003, CG-008, CG-009 and CG-010. Earlier ticket evidence remains historical. This suite does not replace backend tests or a manual live integration smoke check; future feature behavior needs tests when implemented.
- Test guide and commands are in `frontend/tests/README.md`; no product behavior was changed. Test-only findings fixed during setup: overly broad API interception caught source-module URLs, and the first Tab was pressed before the page finished rendering. Interception now checks `/api/` paths and the keyboard scenario waits for the page heading.

---

**Living backlog:** v1.0 is intentionally open to further stories. Recheck API prices/quotas/terms before a public launch; this plan is a learning-project baseline, not permission to redistribute restricted data or operate a live paid service.
