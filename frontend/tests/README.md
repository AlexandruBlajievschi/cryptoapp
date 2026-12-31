# Frontend tests

Start with a scenario name. Each name states what a user should experience, and the assertions state the expected result directly. All unit, component and browser scenarios use `it(...)`. The browser helper exports the Playwright runner as `it`, preserving its fixtures and runtime-error checks.

## Find the right file

CG-039.4 uses `../e2e/support/outagePortfolio.ts` in two browser journeys.
`portfolio.spec.ts` checks missing valuations, preserved holdings and history,
then recovery on Refresh. `marketJourney.spec.ts` checks that retained market
prices can coexist with unavailable portfolio valuations. Run both from
`frontend` with `npm.cmd run test:e2e -- --grep "shows retained prices|keeps positions"`.

CG-034.6 uses `unit/portfolioApi.test.ts` for CSV response validation,
`components/portfolio.test.tsx` for cancellation, account changes and retry,
and `../e2e/portfolio.spec.ts` for desktop and mobile downloads from page two.
The backend test `PremiumAnalyticsAndCsvFollowSubscriptionAndOwnership`
checks ownership against stored transactions.

CG-023 coverage in `components/sentiment.test.tsx` includes the score boundaries,
missing or malformed data, loading and retry. `../e2e/marketJourney.spec.ts`
checks attribution, layout and independent recovery on desktop and mobile.

| File                                 | What it checks                                                                                                                                                |
| ------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `components/premium.test.tsx` | Account icon during refresh, failure, account switches, late responses and Checkout confirmation. Browser checks in `../e2e/navigationAndLayout.spec.ts` and `../e2e/account.spec.ts` cover crown visibility, expiry, keyboard access, fresh and stale focus, and login and logout across tabs. Concurrent unauthorized reads share a session check in `components/portfolio.test.tsx`. |
| `components/learning.test.tsx`       | Lesson loading, retries, empty lists, glossary search, unknown lessons and safe Markdown                                                                      |
| `unit/learningApi.test.ts`           | Malformed responses and mismatched lesson slugs                                                                                                               |
| `../e2e/learningJourney.spec.ts`     | Six lessons, navigation, direct reload, drawer scroll position and keyboard glossary lookup using the backend seed files as browser fixtures                  |
| `components/dashboard.test.tsx`      | Loading, empty market, malformed responses, retry, automatic requests on return, search/header sorting and row navigation                |
| `components/coinDetails.test.tsx`    | URL IDs, loading, definitions, not found, invalid IDs, outages, retry, mismatched data, automatic requests on return, coin switching and unavailable quote dates |
| `components/navigation.test.tsx`     | Seven destinations, active link, keyboard navigation and unknown-page recovery                                                                                |
| `unit/http.test.ts`                  | GET/POST/PUT/PATCH/DELETE, JSON bodies, empty responses, status errors, parsing, network failures, cancellation and timeout                                   |
| `unit/marketApi.test.ts`             | Market endpoint URLs and response-envelope/detail validation                                                                                                  |
| `unit/marketFormatting.test.ts`      | USD prices, tiny/zero/unavailable values, percentages, market caps and UTC freshness                                                                          |
| `unit/marketSearchAndSort.test.ts`   | Search, all column directions, three-click sort behavior, ties, unavailable values and immutable source data                                                  |
| `../e2e/marketJourney.spec.ts`       | Incremental rows, dashboard-to-coin journeys, direct reload, not found, keyboard sorting, shared footer and full-value percentage tooltips                    |
| `../e2e/navigationAndLayout.spec.ts` | Real-browser navigation, skip link, focus indication, mobile table scrolling, viewport fit and unknown pages                                                  |

## Read a scenario

The longer tests use three familiar steps:

```tsx
it('checks the API on return and hides expired prices on failure', async () => {
  // Arrange: show a successful snapshot, then make the next response fail.
  // Act: open a coin and return to the dashboard.
  // Assert: the error appears with Try again and the old prices are hidden.
})
```

Short formatting tests have only an input and expected output; extra setup would obscure the behavior. Named coins (`bitcoin`, `ethereum`, `litecoin`) make expected ordering readable. The search/sort tests freeze the source data so accidental mutation fails immediately.

The `support/` folder contains infrastructure, not scenarios: standard API responses, shared coin data and the real app's router/theme/query providers. Component tests call the actual API helpers and render the actual routes; they do not mock React Query or router hooks. Every test gets its own query cache, and cleanup restores mocked requests. Browser tests use an isolated Vite server and intercept only URLs whose path begins with `/api/`.

## Run the tests

Use Node.js 22.14 or newer. From `frontend/`:

```powershell
npm ci
npm test
npm run test:types
```

`npm test` prints every scenario name and result. To focus on one feature:

```powershell
npm test -- tests/components/dashboard.test.tsx
npm test -- tests/unit/http.test.ts
npm run test:watch
```

For browser tests, install Chromium once and run:

```powershell
npx playwright install chromium
npm run test:e2e
```

On Windows you can use installed Microsoft Edge instead of downloading Chromium:

```powershell
$env:PLAYWRIGHT_CHANNEL = 'msedge'
npm run test:e2e
```

Playwright runs each browser scenario at 1440x900 and 320x740. It starts and stops its own frontend on `127.0.0.1:4174`; keep that port free. Your normal frontend on port 5173 can stay running. The backend, database and external provider are not required. Failed browser runs retain traces under the ignored `test-results/` directory.

## Verification and limits

Verified on 12 December 2026: 91 unit/component scenarios across seven files, plus ten browser scenarios at two widths (20 executions). Production build, application/test TypeScript, ESLint and formatting checks also passed. Compatible development-tool dependency updates cleared the advisories reported during installation; the final npm audit reported zero vulnerabilities.

The final coverage review added successful coin refresh, switching coins while the new request is pending, invalid quote timestamps, footer consistency on both screens, and full-value percentage tooltips that do not trigger row navigation. Generated browser reports are ignored by ESLint and Prettier, including when checks run alongside Playwright. The developer confirmed manual frontend checks were all good on 12 December 2026.

## Coverage of the current application

| Implemented area                                       | Persistent evidence                                                                                                                            |
| ------------------------------------------------------ | ---------------------------------------------------------------------------------------------------------------------------------------------- |
| App shell, Home and seven navigation destinations      | Navigation component scenarios and desktop/mobile browser navigation                                                                           |
| Dashboard and market table                             | Loading/empty/error/retry, refresh retention, search/sort integration, cache reuse, ID-based row navigation and percentage tooltip interaction |
| Coin detail route                                      | Loading/valid/invalid/missing/error cases, retry, refresh success/failure, isolated coin data, quote timestamps, direct URL and reload         |
| Shared market footer                                   | Source and learning note appear once inside the centered footer on both screens at both browser widths                                         |
| API request functions and HTTP helper                  | Success/failure contracts, all HTTP methods, JSON parsing/body handling, cancellation and timeout                                              |
| Formatting and search/sort helpers                     | Boundary values, alphabetical/numeric ordering, reset cycles, immutable inputs and refreshed snapshots                                         |
| Responsive styles and keyboard access                  | Desktop/mobile viewport fit, visible focus, skip link, sorting keys and keyboard table scrolling                                               |
| Watchlist | Guest prompts, account changes, saving and removal, capacity conflicts, quote fallback and retries in `components/watchlist.test.tsx`. See `unit/watchlistAccess.test.ts` for selection and access rules. Premium creation, selection, conflicts, verification, downgrade and reactivation use controlled plan and list responses. Free and Premium flows at both widths in `../e2e/watchlist.spec.ts`. |
| Portfolio | Account changes, closed trades, quote outages, retries, Premium transitions and unavailable versus zero analytics in components/portfolio.test.tsx. Desktop and mobile returns, Premium metrics, downgrade, readability and paging in ../e2e/portfolio.spec.ts. |
| Simulated trades | Input recovery, repeated submissions and account switches in `components/trading.test.tsx`. Purchase through full sale at both widths in `../e2e/trading.spec.ts`. |
| Premium plans and Checkout | Comparison, request counts, delayed refresh, renewal, account changes, protected POST, cancellation, both webhook timings, two-second polling, 30-second timeout and retry with fake timers in `components/premium.test.tsx`. Both widths in `../e2e/navigationAndLayout.spec.ts` check the original crown and badge during session validation, request counts, reload and expiry. See the [Network checks](../README.md#checking-premium-refreshes-cg-0347). |

The old `tests/marketView.test.mjs` has been replaced by the readable Vitest search/sort file above. The former Node TypeScript-stripping command is no longer needed. Test files have their own TypeScript configuration, so Node/test globals do not enter the application configuration.

### Stale price checks

From `frontend`, run `npm run test:e2e -- --grep "shows retained prices"`
for the desktop and mobile journey through Dashboard, a mixed watchlist and
signed-in coin details. Playwright intercepts API calls and serves a stale
detail until recovery, then a new price and timestamp on retry. Add `--debug` to step through it.
Vitest covers both directions of mixed freshness, retry request counts,
expired fallback and an open simulated trade dialog losing its fresh quote.

These tests use controlled API responses. Check the real backend separately when accepting an integration change. See the [watchlist manual checks](../README.md#watchlist-cg-021).
