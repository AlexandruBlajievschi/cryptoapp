# Frontend tests

Start with a scenario name. Each name states what a user should experience, and the assertions state the expected result directly. All unit, component and browser scenarios use `it(...)`. The browser helper exports the Playwright runner as `it`, preserving its fixtures and runtime-error checks.

## Find the right file

| File                                 | What it checks                                                                                                                                                |
| ------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `components/learning.test.tsx`       | Lesson loading, retries, empty lists, glossary search, unknown lessons and safe Markdown                                                                      |
| `unit/learningApi.test.ts`           | Malformed responses and mismatched lesson slugs                                                                                                               |
| `../e2e/learningJourney.spec.ts`     | Six lessons, navigation, direct reload, drawer scroll position and keyboard glossary lookup using the backend seed files as browser fixtures                  |
| `components/dashboard.test.tsx`      | Loading, empty market, malformed responses, retry, refresh, preserved prices/timestamps, search/header sorting, cache reuse and row navigation                |
| `components/coinDetails.test.tsx`    | URL IDs, loading, definitions, not found, invalid IDs, outages, retry, mismatched data, failed/successful refresh, coin switching and unavailable quote dates |
| `components/navigation.test.tsx`     | Seven destinations, active link, keyboard navigation and unknown-page recovery                                                                                |
| `unit/http.test.ts`                  | GET/POST/PUT/PATCH/DELETE, JSON bodies, empty responses, status errors, parsing, network failures, cancellation and timeout                                   |
| `unit/marketApi.test.ts`             | Market endpoint URLs and response-envelope/detail validation                                                                                                  |
| `unit/marketFormatting.test.ts`      | USD prices, tiny/zero/unavailable values, percentages, market caps and UTC freshness                                                                          |
| `unit/marketSearchAndSort.test.ts`   | Search, all column directions, three-click sort behavior, ties, unavailable values and immutable source data                                                  |
| `../e2e/marketJourney.spec.ts`       | Real-browser dashboard-to-coin journeys, direct reload, not found, keyboard sorting, shared footer and full-value percentage tooltips                         |
| `../e2e/navigationAndLayout.spec.ts` | Real-browser navigation, skip link, focus indication, mobile table scrolling, viewport fit and unknown pages                                                  |

## Read a scenario

The longer tests use three familiar steps:

```tsx
it('keeps prices and retrieval time when refresh fails', async () => {
  // Arrange: show a successful snapshot, then make the next response fail.
  // Act: click Refresh prices.
  // Assert: the warning appears while the old prices and timestamps remain.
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
| Account, Portfolio, Premium and Watchlist placeholders | Navigation coverage; feature behavior will need tests when implemented                                                                         |

The old `tests/marketView.test.mjs` has been replaced by the readable Vitest search/sort file above. The former Node TypeScript-stripping command is no longer needed. Test files have their own TypeScript configuration, so Node/test globals do not enter the application configuration.

These tests verify the implemented frontend with controlled API responses. They do not prove live-provider availability, backend/database correctness or future account/portfolio/watchlist behavior. The placeholder screens receive navigation coverage; add behavior tests as those features are implemented. Keep a separate manual real-backend smoke check when accepting an integration change.
