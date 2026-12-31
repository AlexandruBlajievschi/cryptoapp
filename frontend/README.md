# CryptoGuide frontend

React and TypeScript frontend built with Vite. CryptoGuide is an educational cryptocurrency app with a simulated portfolio; it does not execute real trades.

CG-002 provides a CryptoGuide landing shell and responsive top navigation. Dashboard connects to the market API through CG-003 and includes the CG-008 market table and CG-009 coin detail screen. Learn provides public lessons and a glossary (CG-013). Run the backend for market and learning data.

## Application shell

Mantine supplies the base styles through `@mantine/core/styles.css`. The app and component tests share `src/theme.ts` for typography and responsive container defaults. `src/App.tsx` contains the keyboard skip link and route outlet. `src/components/AppHeader.tsx` shows inline links on desktop and a menu drawer below 62em. Sign in opens the shared login and registration form in a React portal. The account icon opens `/account`, which also supports direct guest visits. Press Tab from a fresh page to reveal Skip to content, then Enter to focus the main region.

### Loading and navigation checks (CG-017.1)

1. Visit Home and Dashboard. The scrollbar gutter stays reserved so the header remains aligned. Open Sign in, switch to Register and close with Escape, the close button or the backdrop. The URL and page state should stay intact. At 320px the menu opens in a drawer. Verify Escape closes it, selecting a link navigates and the account action stays on the right.
2. Throttle the network in DevTools and reload Dashboard, a coin, Learn and Account. Open a lesson, glossary and quiz. Each initial request should show a matching placeholder until data arrives. There is no timer, so fast responses can finish before the browser paints the placeholder.
3. Open a coin and return to the dashboard. Verify the browser requests the snapshot again. Scrolling appends ten rows at a time without fetching more prices.
4. Emulate reduced motion and confirm the Mantine skeletons stop pulsing. Loading content appears directly without a separate fade.

## Prerequisites

Install Node.js and npm. The installed Vite version requires Node.js `^20.19.0 || >=22.12.0`; use a supported Node.js LTS release satisfying that range.

Check your installation:

```powershell
node --version
npm --version
```

On Windows PowerShell, if execution policy blocks `npm.ps1`, use `npm.cmd` in place of `npm` in the commands below. No execution-policy change is needed.

## Install and run

From the repository root:

```powershell
cd frontend
npm ci
npm run dev
```

`npm ci` installs the versions recorded in `package-lock.json`. Use `npm install` when intentionally adding or updating dependencies, and commit the resulting lockfile changes.

Open the URL printed by Vite, normally `http://localhost:5173`. If the port is occupied, Vite may select another. Saving source changes updates the browser through hot module replacement. Stop the server with `Ctrl+C`.

## Available commands

Run these from `frontend/`:

| Command                | Purpose                                                                    |
| ---------------------- | -------------------------------------------------------------------------- |
| `npm run dev`          | Start the development server                                               |
| `npm test`             | Run readable unit and component scenarios (Node.js 22.14+)                 |
| `npm run test:watch`   | Rerun tests while editing                                                  |
| `npm run test:types`   | Typecheck test files and configuration                                     |
| `npm run test:e2e`     | Run desktop/mobile browser journeys                                        |
| `npm run lint`         | Run ESLint                                                                 |
| `npm run format`       | Format frontend source, configuration and documentation with Prettier      |
| `npm run format:check` | Check formatting without changing files                                    |
| `npm run build`        | Check TypeScript with `tsc -b`, then create a production bundle in `dist/` |
| `npm run preview`      | Serve an existing production build locally for inspection                  |

To inspect the production build:

```powershell
npm run build
npm run preview
```

Use the URL printed by the preview server. Preview is for local verification, not production hosting.

## Dashboard API connection (CG-003)

Start PostgreSQL, the backend and frontend with `make up` from the repository root, then open `/dashboard` using the frontend URL printed by Vite. Restart an already-running Vite server after pulling proxy configuration changes.

- Vite forwards `/api` requests to `http://localhost:5123`. The browser requests `/api/market/coins?limit=50&allowStale=true`; provider requests remain in the backend.
- `src/api/getMarketCoins.ts` requests the first 50 coins and unwraps the backend's `{ data: [...] }` response. Shared coin and list response types live in `src/types/market.ts`. Shared JSON HTTP helpers (`getJson`, `postJson`, `putJson`, `patchJson`, `deleteJson`), status checks, timeout and cancellation live in `src/lib/http.ts`. POST/PUT/PATCH serialize an optional JSON body and set Content-Type only when a body is provided. Successful empty responses (including HTTP 204) return `undefined`; mutation helpers default to a `void` response type. Specify the response type when an endpoint returns JSON. Keep each future API call in its own file in `src/api/` for now.
- Market queries check the API on page entry and release inactive data. The backend shares quotes for five minutes from the first successful fetch. There is no polling, automatic retry, focus or reconnect refresh. An open page keeps its snapshot until navigation, reload or manual retry.
- Dashboard URL search parameters do not control this request. Infinite scrolling is deferred; the current request always loads the first 50 coins.
- Navigating back sends a new API request. Reloading the browser leaves the shared backend cache intact.
- Dashboard uses the CG-008 market table described below, with loading, empty and error states.

### Stale market prices (CG-039.3)

Dashboard, coin details and watchlists request display fallback. Each market
helper returns `{ data, isStale }`. Only `X-Cache: STALE` marks a successful
response as outdated. Quote time comes from `lastUpdatedUtc`. Retrieval time
records when the browser received the result. A page left open does not poll
or change freshness on a timer.

To check recovery with local fixtures, use the [browser test guide](tests/README.md#stale-price-checks).
For manual checks with a local API stub, serve valid listing and detail JSON
and change only the response headers or status as follows.

1. Return `X-Cache: HIT`. Check the normal Dashboard and signed-in coin page.
2. Return `X-Cache: STALE` and reload. Check the yellow warnings and original
   UTC quote times. Search the table and verify Buy and Sell are disabled.
   Select **Try again** while still stale. Trading should remain disabled.
3. Save two fixture IDs in the stub watchlist. Include one in the stale listing
   and serve the other through a fresh detail response. Only the listed coin
   should show **Stale price**. Reverse the headers and check the other row.
4. Return 503 on retry. Check the affected price becomes unavailable and
   watchlist removal still works. Return a new quote with `X-Cache: MISS`
   and retry. Check updated prices, cleared warnings and eligible trade controls.

To inspect the connection, open browser DevTools, select Network, reload Dashboard and inspect the market-coins request: HTTP 200 with a `data` array. The existing `docs/api/CryptoGuide.postman_collection.json` and `docs/api/Market.http` can inspect the same backend endpoint directly at `http://localhost:5123`.

To check failure behavior, stop the backend and reload Dashboard. A controlled error and a Try again button should appear. Restart the backend and select Try again to recover.

Verification: headless Edge rendered 50 coins from the real backend through Vite. Temporary local API checks covered loading, cached navigation without another request, empty results, HTTP errors, malformed responses, timeout, manual retry and stopped-backend behavior without interrupting the real backend. No browser runtime errors occurred.

## Market dashboard UI (CG-008)

Dashboard-specific code lives in `src/routes/dashboard/`: `route.lazy.tsx` defines `/dashboard` and its query/page states, `-MarketTable.tsx` renders the table and declares its small props shape inline. Shared display formatting lives in `src/lib/marketFormat.ts`, and coin/API response types live in `src/types/market.ts`. Mantine components and theme/style props provide the Dashboard presentation; there is no Dashboard CSS file. The `-` prefix excludes helper files from TanStack route generation. The list API request remains in `src/api/getMarketCoins.ts`.

- The first 50 coins show rank, name, symbol, USD price, signed 24-hour change and USD market cap. Small prices retain up to eight decimal places; smaller positive values display `<$0.00000001` instead of zero. Market caps use whole dollars. Invalid numeric values display Unavailable.
- Percentage badges use a fixed 104x24 size. Changes of at least 1,000% use compact labels such as +1.5k%; hover or keyboard focus reveals the full percentage, which is also available to screen readers. Positive/negative badges use pale backgrounds with dark text, and failure panels use a pale background with a contrasting blue retry button.
- The centered light-gray table footer groups metric definitions, the CoinMarketCap source link and the learning note, using gray text. Source and learning notes appear only in this footer. Redundant table caption and scrolling-instruction text are removed; the scroll region remains keyboard accessible. Oldest quote is the earliest provider `lastUpdatedUtc` in the displayed list; Retrieved is when the client received the snapshot. Both use UTC. Missing or invalid quote timestamps display Unavailable.
- On narrow screens the table scrolls horizontally within its own focusable region. Tab to it and use the arrow keys to reach the remaining columns; the page itself stays within the viewport.
- A failed request shows Try again. Initial loading, failure and empty results have separate UI states.

For acceptance, open `/dashboard`, inspect all six columns on desktop and at 320px width, scroll the table with touch/keyboard, and verify signed changes, small prices, source and timestamps. Block the market request and reload to see an error. Unblock it and use Try again to recover.

The current Mantine preview was checked with 50 contract-shaped fixture coins at 1440, 768, 375 and 320px widths, including loading/empty/error/retry and failed-refresh data retention. Sixteen focused assertions covered formatting and quote timestamps. Desktop and mobile screenshots were inspected. The live backend returned HTTP 503 during the final check, and the controlled initial error rendered correctly; the developer reviewed the Dashboard UI and approved commit/push after the presentation fixes. Final table regression checks used fixture data at desktop, tablet and mobile widths. These checks are temporary scripts; a persistent frontend regression suite remains test debt.

## Coin details (CG-009)

Click a dashboard row or follow its coin-name link to `/coins/:id` (for example `/coins/1`). The name is a real link supporting keyboard navigation and opening in another tab. Row clicks leave percentage badge interactions and table scrolling available.

- `src/routes/coins/$id/route.lazy.tsx` loads the coin from `GET /api/market/coins/{id}?allowStale=true` using `src/api/getMarketCoin.ts`. Both this GET and the list GET have no request body and require no login. Provider calls remain in the backend.
- Shared coin types and formatters live in `src/types/market.ts` and `src/lib/marketFormat.ts`; dashboard-specific components remain colocated. Both market screens use `src/components/MarketFooter.tsx` for the same centered gray definitions, source link and learning note; coin details add centered quote/retrieval timestamps within that footer. `HttpError` in `src/lib/http.ts` exposes the numeric HTTP status for reliable error classification.
- The screen shows name, symbol, price, signed 24-hour change, market cap, 24-hour volume and rank. Each metric has a visible beginner definition. Source, provider quote time and client retrieval time are shown in UTC.
- Each coin has its own query key. Opening a coin checks the backend cache. Previous prices are hidden on error and Try again requests the coin again.
- Unknown coins (HTTP 404) show Coin not found. Invalid URL IDs show Invalid coin ID without calling the API. IDs must be positive decimal integers within the backend's signed 32-bit range. Other unsuccessful responses, malformed JSON and invalid detail payloads show a service error with manual retry. Back to market is available in every state, including direct visits.

Manual acceptance:

1. Start the frontend and backend as above. Open `/dashboard`, click a row, and check that `/coins/{id}` and the Network request use the coin ID rather than rank. Tab to a coin-name link and press Enter; also check opening it in a new tab.
2. Directly open and reload `/coins/1`. Compare the displayed fields with `GET http://localhost:5123/api/market/coins/1?allowStale=true` in Postman (no body). Check the definitions and timestamps at desktop and 320px width.
3. For an absent ID, obtain a confirmed 404 from `GET /api/market/coins/{id}?allowStale=true` or use a controlled fixture, then open the corresponding frontend URL. Expect Coin not found and a working Back to market link. `/coins/0`, `/coins/abc` and `/coins/2147483648` should show Invalid coin ID without a detail request.
4. Block the coin request and reload. Unblock it and select Try again to recover.
5. Navigate between two coins and back. Each page requests its own ID again. Verify live cache hits in the backend logs.

Agent verification on 12 December 2026: 83 headless Edge assertions passed across 1440px and 320px widths using intercepted contract-shaped API responses. Coverage included row and keyboard navigation, direct reload, cache isolation/reuse, definitions, timestamps, loading, 404, invalid IDs without requests, 502/503/504, malformed JSON/payloads, mismatched response IDs, cancellation, retry recovery and failed-refresh data retention. No browser runtime errors occurred; desktop/mobile screenshots were visually inspected. These are temporary verification scripts; a persistent frontend regression suite remains test debt. The developer reviewed the screen and footer and requested commit/push after presentation changes. Developer confirmed manual real-backend normal/error acceptance on 12 December 2026; CG-009 is Done. Implementation is committed and pushed in `f147de8`.

## Market search and sorting (CG-010)

The dashboard fetches up to 50 quotes per snapshot and renders the first ten rows. Approaching the bottom adds ten more from the same snapshot. Tall screens can show additional batches immediately. The Show more coins button also works without automatic scrolling. Search and sorting run across the entire snapshot before rendering and reset the visible batch.

Dashboard searches and sorts the coins already returned by `GET /api/market/coins?limit=50&allowStale=true` (no body or login). The page introduction identifies the top 50 market dataset; local controls do not make extra API calls.

- Search coins matches any part of a name or symbol, ignoring case and surrounding whitespace. Clearing the input restores the first batch in the selected order.
- Click any column heading to cycle through ascending, descending, then default rank order (smallest rank first). This works for rank, name, symbol, USD price, signed 24-hour change and USD market cap. Name/symbol use case-insensitive alphabetical ordering; the other columns sort numerically.
- Each heading is a keyboard-accessible button: Enter and Space work like clicks. Arrows show the active sort direction, `aria-sort` reports the current ordering, and the button's accessible name describes its next action. Switching columns starts the new column ascending.
- A third click restores default rank ordering while preserving the search. Per developer preference there is no sort dropdown, Reset view button, dataset-help text or Showing X of Y text. Numeric ties use ascending rank then ID for consistent ordering; unavailable selected metric values sort last.
- No matches shows a useful message suggesting a different name/symbol or clearing the search. Sort headers and the shared footer remain available. The message sits outside the horizontal scroll region so it stays readable on mobile. Empty API datasets and initial service failures keep their existing separate states.
- Local search and sorting reset when Dashboard unmounts or the page reloads.
- `src/routes/dashboard/-marketView.ts` derives a new sorted array without modifying TanStack Query's cached array or coin objects. Quote freshness still describes the complete loaded snapshot.

Manual acceptance:

1. Open `/dashboard` with data loaded. Search for a loaded name and then its symbol using mixed case and surrounding spaces. Confirm the rows match; clearing the input restores the loaded dataset.
2. Click each of the six column headings three times. Expect ascending, descending, then default rank order. Check alphabetical name/symbol ordering and numeric price/change/cap ordering. Switch columns and confirm the new column starts ascending.
3. Combine a search with header sorting. The third click should restore default ordering while retaining the search. Search for `no-such-coin` to see the no-match message, then clear the input to recover. Repeat using Tab/Enter/Space and a 320px viewport, and open a filtered coin's detail link.
4. In Network, verify that typing and clicking headers make no API requests. Verify there is no price refresh button.

Search/sort scenarios now live in `tests/unit/marketSearchAndSort.test.ts`, with named coin fixtures and direct expected results. Run `npm test` for the complete unit/component suite. See the [frontend test guide](tests/README.md) for all test files, readable examples and browser-test setup.

Final agent verification on 12 December 2026: 196 headless Edge assertions passed at 1440px, 768px and 320px with controlled 50-coin fixtures. Coverage included all six header cycles, accessible ordering, Enter/Space activation, column switching, retained search on reset, removed controls/text, no matches versus empty API states, no requests for local controls, refresh/retry retention, filtered detail navigation and the shared footer. There was no page overflow or browser runtime error. Desktop/mobile screenshots were visually inspected. Production build/TypeScript, ESLint, formatting and all 32 persistent tests passed. Browser checks remain temporary scripts; persistent browser regression coverage remains test debt. Developer confirmed manual search, column-sort/reset and no-match acceptance and requested commit/push on 12 December 2026; CG-010 is Done.

## Premium plans (CG-034.1)

Open `/premium` at desktop and mobile widths. Guests can compare benefits
and sign in. With a Free account, expect the Free badge and an upgrade button.
Starting Checkout creates a Stripe sandbox session. Follow the
[sandbox checks](../README.md#hosted-premium-checkout-cg-030) only when
authorized. After Checkout, the page displays the plan confirmed by the API.

Check that both cards list lessons, quizzes, saved progress and simulated
trading under the centered heading. The Premium card keeps the sandbox
notice below its benefits. Active subscribers see their renewal or scheduled
end date in local time. Customers with `canManageBilling` can open **Manage
subscription** even on Free for payment recovery. The portal opens in the
same tab. Returning to `/premium?portal=return` checks entitlements once.
Use **Refresh subscription** if the webhook is delayed. Follow the
[portal checks](../README.md#stripe-customer-portal-cg-035) for sandbox acceptance.
Switch accounts and
confirm that the old badge disappears. In browser developer tools, block
`/api/billing/entitlements`, reload and check that neither a current plan
nor an upgrade button appears. Unblock the request and retry.

The app loads `/api/me` at startup and after login. The result stays fresh
for five minutes. Returning to a visible tab or reconnecting checks a stale
session. Time passing and ordinary navigation alone trigger no session read.
An idle page can therefore show an expired account until the next check.
Protected requests still validate the cookie on the server. Concurrent 401s
share a session check. A failed check offers retry on Account. Simulated
trades and CSV downloads keep their additional identity checks.

Tabs on the same origin use BroadcastChannel to announce login and logout
without sending identity data. Each receiving tab checks the server after
login. Confirmed logout clears the local session in all listening tabs.
Browsers without BroadcastChannel rely on reload or the next session check.

While the page stays open, learning progress stays fresh for five minutes
and watchlist membership for one minute. Switching tabs or reconnecting
refreshes stale data. Saving changes still refreshes the affected data
immediately. Leaving the last screen using that private data clears its cache.

Entitlements load on sign-in and reload. The same account keeps its verified
plan badge through background checks until expiry or a confirmed downgrade.
Protected features still require successful verification and server authorization.
The individual feature screens are tracked in CG-034.4 through CG-034.6.

### Checkout returns (CG-034.2)

On `/premium?checkout=success`, the signed-in account checks entitlements
immediately. If the webhook arrived first, verify the Premium badge.
If the API still reports Free, a centered spinner replaces the plan comparison
while the page checks every two seconds. Navigation stays available. When
confirmed, the same comparison appears as on a regular visit. Retry actions appear above the cards.
Only verified entitlements can activate Premium.

To check the delayed path locally, use the mocked Checkout scenarios in
`tests/components/premium.test.tsx` or override the entitlement response in
browser developer tools with the [Free fixture](../backend/README.md#premium-entitlements-cg-032).
After 30 seconds, verify that polling stops and **Check again** appears.
Remove the override and retry. A fresh Free response starts a new window.
Block the entitlement request to check the error, unblock it and select
**Retry subscription check**. Inspect Network for GET requests only to
the entitlement endpoint and no automatic Checkout POST.

Open `/premium?checkout=cancel` on Free and Premium accounts. Check that the
existing plan remains visible after verification. Only a deliberate upgrade
click can start Checkout. Guests should see sign-in on either return URL.

### Premium account icon (CG-034.3)

The header and plan comparison share one entitlement check through
`useEntitlements`. Guests make no entitlement request. The blue user icon
keeps Account available while verification is pending or fails. A confirmed
Premium plan shows a gold crown through same-account refreshes, including
when cancellation is scheduled. Checkout confirmation uses the same check,
so the header cannot restart polling after a timeout.

On desktop and mobile, sign in with a Free account and then an existing
Premium account. Check the icon on Home and Premium. Tab to Account and
press Enter to open `/account`. Verify that the link keeps its name and
has the description **Premium** only while the crown is visible. Block the
entitlement request on Premium and reload. Check that the blue icon still
opens Account. Unblock the request and retry on Premium. Sign out and
confirm that **Sign in** replaces the crown. Switch to Free and check
that the old crown never appears.

### Checking Premium refreshes (CG-034.7)

1. In DevTools Network, filter by `entitlements` and reload as a subscriber.
   Expect one GET. Navigate between Premium and Account, switch tabs and
   return, reconnect and wait two minutes. Expect no further plan requests.
   Filter by `/api/me` and confirm no repeated GETs. After five minutes,
   switch away and back. Expect one session check, then none on immediate
   repeat. With throttling on, watch the crown and Current plan badge
   throughout that check. Open Account in a second tab. Log out and back
   in from the first and confirm both tabs follow the active account.
2. With local response overrides, return Premium with a period end a minute
   ahead. Change the next response to a later end for renewal or Free for
   downgrade. Expect one GET at expiry. Block it to check that Premium
   disappears, Free features remain usable and Retry subscription check
   recovers after unblocking. Reload with Free and verify the crown stays gone.
3. Use a local fixture returning 403 for CSV export. Expect one export attempt,
   one plan check and no download. A 401 instead checks the session. A network
   failure offers a manual retry without changing the plan. No Stripe write
   is needed. Repeat at desktop and mobile widths.

## Persistent frontend regression tests

The [test guide](tests/README.md) maps each implemented area to its test file and explains Arrange / Act / Assert with a plain-language example. `npm test` runs Vitest/Testing Library scenarios; `npm run test:e2e` runs Playwright journeys in a real browser. The previous temporary browser checks recorded above are historical evidence; the core dashboard/detail/navigation behaviors now also have persistent coverage.

Verification on 12 December 2026: 91 unit/component scenarios and 20 desktop/mobile browser executions passed. The developer confirmed manual frontend checks were all good on 12 December 2026. Both app and test TypeScript checks, lint, formatting and production build passed. Test responses are controlled locally; a running backend is not required. Use Node.js 22.14+ for the test tools. The app retains its existing development/runtime behavior.

## Formatting, linting and TypeScript

Prettier is configured in `.prettierrc.json` to use single quotes, no semicolons and LF line endings. Run `npm run format` to format the frontend. Generated output, dependencies, local files and the npm lockfile are excluded in `.prettierignore`. `eslint-config-prettier` disables ESLint rules that conflict with Prettier.

ESLint is configured in `eslint.config.js` for TypeScript and TSX files. It includes:

- Recommended JavaScript and TypeScript rules.
- React Hooks rules.
- TanStack Router React recommended rules for route option ordering and focused router state subscriptions.
- TanStack Query recommended rules for query keys, stable query clients and other query usage patterns.

`dist/` is excluded from linting. ESLint checks coding patterns; TypeScript checks types. Run formatting, lint and type checks before committing:

```powershell
npm run format:check
npm run lint
npx tsc -b
```

The current ESLint configuration uses `tseslint.configs.recommended`, without type-aware lint rules. If needed later, follow the [typescript-eslint typed linting guide](https://typescript-eslint.io/getting-started/typed-linting/) to enable `recommendedTypeChecked` and its parser configuration. Extra React lint plugins and React Compiler are not currently configured.

Application TypeScript strict mode is enabled in `tsconfig.app.json`.

## Project files

| Path                 | Purpose                                            |
| -------------------- | -------------------------------------------------- |
| `src/main.tsx`       | React application entry point                      |
| `src/App.tsx`        | Current application component                      |
| `src/`               | Application components, styles and imported assets |
| `public/`            | Static assets served directly                      |
| `vite.config.ts`     | Vite configuration and React plugin                |
| `tsconfig.app.json`  | TypeScript settings for application code           |
| `tsconfig.node.json` | TypeScript settings for Vite tooling               |
| `eslint.config.js`   | ESLint rules                                       |

TanStack Router handles navigation using file-based routes in `src/routes/`. Each page component is defined directly in its `.lazy.tsx` route file; there is no separate `pages` folder. The shared navigation and outlet are in `App.tsx`, mounted by `src/routes/__root.tsx`; unknown URLs display the NotFound component defined in the root route. The Vite plugin generates `src/routeTree.gen.ts` when starting the dev server or bundling. Keep this generated file committed for TypeScript checks on fresh checkouts; do not edit it manually. It is excluded from ESLint and Prettier.

The optional React Refresh ESLint plugin is not installed. Vite React support still provides automatic development updates where supported; route edits can trigger a full-page reload, and manual reloads are always available. TypeScript, React Hooks, TanStack Router and TanStack Query lint rules remain enabled.

Persistent regression coverage now includes dashboard, coin details, API/HTTP handling, formatting, search/sort, navigation and desktop/mobile browser journeys. See the [test guide](tests/README.md). CG-002 was verified with temporary headless Edge checks at desktop (1440px) and mobile (320px) widths: all seven links work by click and keyboard, deep-link refresh works, active links and keyboard focus are visible, and the navigation wraps without horizontal overflow. Skip-to-content and NotFound recovery were also checked. See the backlog for acceptance evidence.

Keep `node_modules/`, `dist/` and credentials out of Git. Frontend environment variables exposed through Vite's `VITE_` prefix are visible to browser users; never put provider keys or other secrets in them.

Use the shared [conventional commit policy](../docs/Conventional_Commits.md) and [product backlog](../docs/CryptoGuide_Product_Backlog.md) for ticket scope.

## Learning pages (CG-013)

Start the API and PostgreSQL with `make up` from the repository root. In a separate terminal, run `npm run dev` from `frontend`. Open the Vite URL and choose Learn. No login is needed.

1. Check six numbered cards in curriculum order. Start learning opens What is crypto? and the first lesson has no Previous link.
2. Open Blockchain from its card or reload `/learn/blockchain`. Check Lesson 2 of 6, formatted headings, example and takeaways. The bar indicates position in the curriculum. It does not store progress.
3. Scroll to the example, open Glossary and search for Hash. Expand the definition and close with Escape. Check that the same passage remains visible.
4. Check All lessons at the top of lesson one and Previous lesson on later lessons. At the bottom, Back to all lessons sits on the left. Next lesson changes to Take the quiz on the final lesson.
5. On the Glossary tab, check 25 terms. Try `  WaLLeT  `, a missing term and clearing the search. Filtering runs locally.
6. Visit `/learn/unknown-lesson` and return via All lessons. With a fresh page and the API offline, verify the error and retry after restarting the API.
7. Repeat at a narrow width, check for horizontal overflow and use Tab, arrow keys and Enter to navigate.

The overview and reader share TanStack Query data. The glossary loads on demand. The reader uses react-markdown with an allowlist of text elements and skips raw HTML. Lesson order comes from the API.

## Saved learning progress (CG-018)

1. As a guest, check the sign-in prompt and practise the quiz. Sign in with a new account. The overview should show zero completed lessons.
2. Read a lesson and choose **Mark as completed**. Return to Learn and check the card and completed lesson count. The reader's separate position bar still shows curriculum order.
3. Submit the quiz, including a wrong answer. Verify **Quiz completed**. Retry and reload. The completion remains while answers and scores reset.
4. Log out, then sign in with a second account. Verify a fresh overview and quiz. Complete a different lesson. Return to the first account and verify only its original progress appears.
5. Block the lesson PUT in DevTools, try saving a new lesson, then unblock and retry. Confirm the application only shows completion after the server confirms it.

## Quiz (CG-014.1)

With the seeded backend running, open Learn → Quiz or select Take the quiz at the end of Risks and scams. Start Crypto basics. Check that Next requires a selection, change a previous answer and complete all five questions. Submit and compare the score, correct answers and explanations with the response in the Network panel. Retry should clear every selection. Back to lessons should open the lesson list.

To check recovery, switch the browser offline before submitting. Restore connectivity and try again with the same answers. Attempts only live in the open quiz. Leaving the tab or reloading clears them.

## Accounts (CG-017)

Start PostgreSQL and the development API as described in [the backend README](../backend/README.md), then run `npm run dev` here. Keep the same browser host throughout the test. Vite proxies `/api` to port 5123.

1. Open Learn as a guest. A 401 from `GET /api/me` is expected. Open **Sign in** and choose **Register**.
2. Use a disposable email. Try `Example42` and check that four segments fill and the symbol is missing. Add `!` to turn all five segments green. Remove a character class and check that progress drops. Create account stays disabled until the email is valid, every rule passes and both passwords match. Submit matching values. Registration returns you to login with the email filled in and the password cleared.
3. Try registering the same email, then try logging in with a wrong password. Verify friendly errors. Check the Network panel for a fresh antiforgery request before each POST.
4. Log in with **Remember me** unchecked. Verify the dialog closes on the original page. Click the account icon and check your email on **My account**, reload and verify you remain signed in. In DevTools check that the Identity cookie is HttpOnly and expires at the end of the session. Log out and reload.
5. Repeat with **Remember me** checked. The cookie should have a fixed expiry (seven days by default). Restart the browser using the same profile and verify the account is restored. Session restore settings can also preserve session cookies, so inspect the actual expiry.
6. In each mode delete the Identity cookie to simulate expiry. Reload or wait up to a minute in the active tab. Verify the login form returns and public pages still work.
7. With Vite running, stop the API and reload `/account`. Verify the retry option, restart the API and retry. Repeat the main flow using a keyboard and a narrow viewport.

The checklist, progress bar and submit button share the frontend rules in `src/routes/account/-passwordRules.ts`. Update this list when changing the Identity policy. The API still validates registrations and returns field errors.

Run `npm run test:e2e -- account.spec.ts` for the desktop and mobile account scenarios with mocked endpoints.

## Dashboard sentiment (CG-023)

Start with `make up` from the repository root and open `http://localhost:5173/dashboard`.
The card requests `GET /api/market/sentiment` independently of coin prices.
The backend reuses a valid reading for one hour. Reopening Dashboard checks the API again.

1. Compare the score, classification and UTC update time with the response in
   DevTools or the [sentiment Postman collection](../docs/api/Sentiment.postman_collection.json).
   Check that the pointer matches the score and **Source: Alternative.me** links to the index.
2. Block `*/api/market/sentiment` in the browser's Network request blocking panel,
   then reload. The card should offer **Retry sentiment**. Search and sorting should
   still work when quotes are available. Unblock the request and retry. Only the
   sentiment request should repeat.
3. Use a local response override for the sentiment request with
   `{"data":{"isAvailable":false,"score":null,"classification":null,"timestamp":null}}`.
   Reload and check for an unavailable message with no score or gauge. Remove the override.
4. Block `*/api/market/coins*` instead and reload. The card should still show the
   reading when available. Clear request blocking and repeat at 320px width.

## Premium portfolio analytics (CG-034.5)

Open `/portfolio` with a confirmed Premium test account. Compare the summary
with `totalCostBasisUsd` and `totalUnrealizedPnlUsd` in the Network response
for `GET /api/portfolio`. Cost basis covers the units you still hold at their
average purchase price. Each position shows its basis, share of portfolio
value and signed unrealised USD gain or loss alongside the basic figures.

1. Check gains, losses and a break-even position at desktop and 320px widths.
   The empty portfolio has zero totals. A zero total value leaves allocation
   unavailable.
2. With a missing quote fixture, check that basis remains visible. Allocation
   and total USD profit show **Unavailable**. A priced position can still show
   its own USD profit. A returned zero should display as zero.
3. Switch the entitlement fixture to Free and reload. Check that the summary
   and holdings lose their Premium metrics while average buy price, percentage
   return and history remain. Restore Premium and repeat.

Run `npm run test:e2e -- portfolio.spec.ts` from `frontend` for the desktop and
mobile fixture checks without billing changes. The component suite covers
plan changes while the page stays open and recovery after failed reads.

## Export simulated transactions (CG-034.6)

On `/portfolio`, confirmed Premium subscribers can select **Export CSV**
beside **Transaction history**. The download contains the account's full
simulated history, even from page two. Empty history produces a header only.
Guests and Free users have no export button.

1. With an existing local Premium test account, compare the transaction IDs
   in `portfolio-transactions.csv` with that account's history across pages.
   Check that another account's trades are absent.
2. Throttle the network and double-click the button. Expect **Exporting…**
   and a single `GET /api/portfolio/export.csv`. The app checks `/api/me`
   before saving in case another tab changed accounts.
3. Block `*/api/portfolio/export.csv` in DevTools. Check that the history
   remains usable and no file appears. Unblock and select **Try again**.
4. With local fixtures, return 401 to recheck the session or 403 to recheck
   Premium access. Neither response downloads a file or repeats the export.
   Sign in again if the session expired. Confirm a downgrade removes export.
5. Run `npm run test:e2e -- portfolio.spec.ts` from `frontend` for desktop
   and mobile checks of the filename, contents and recovery.

## Portfolio outage and recovery (CG-039.4)

From `frontend`, leave port 4174 free and run the following command.
Playwright supplies the account, portfolio and transaction responses.

```powershell
npm.cmd run test:e2e -- --grep "keeps positions" --debug --project=desktop
```

1. Step over navigation to `/portfolio` and the warning assertion in the
   Playwright Inspector. Check **Some prices are unavailable**. The total,
   current price, holding value and return should read **Unavailable**.
2. Check that Bitcoin still shows two units with a $2 average buy price.
   Transaction history should show one **BUY** for $4. In Network, both
   portfolio and transaction requests should succeed during the outage.
3. Step over the test's **Refresh** click and wait for the warning to clear.
   Check the $2 price, $4 holding value, $4 total and genuine 0.00% return.
   The original purchase should still be there.
4. Repeat with `--project=mobile`. To inspect the dashboard, portfolio,
   watchlist and coin details together, change the filter to
   `--grep "shows retained prices"`. That journey restores Bitcoin at
   $61,000 and revisits the portfolio with a $122,000 total.

The [backend walkthrough](../backend/README.md#verify-independent-features-during-an-outage-cg-0394)
checks actual sign-in, lesson reads, database history and circuit recovery.

## Portfolio dashboard (CG-027)

Start the current backend and frontend with `make up` and open
[Portfolio](http://localhost:5173/portfolio). The simulation notice stays visible
for guests and account holders.

1. Sign in with an existing account. Check the empty state or compare the holdings
   with `GET /api/portfolio` in the browser's Network tab. Verify the total,
   prices, quantities and signed unrealised percentages.
2. Use the [simulated trade form](#simulated-trades-cg-028) to buy a coin.
   Confirm that the newest trade appears first. For trades submitted from
   Postman, sign in with the same account and select **Refresh** in the browser.
3. Sell the remaining balance. The position leaves Holdings and its trades stay
   in Transaction history. With more than ten trades, use **Next** and **Previous**.
   Paging should request only history. Check the same flow at 320px width.
4. Sign out and confirm that private rows disappear. Sign in as a different user
   and check that only their data appears.
5. For a retry check, block `*/api/portfolio/transactions?*` in browser developer
   tools and reload. Holdings should still work. Unblock and select **Try again**.
   If a provider quote is unavailable, the total and dependent figures show
   **Unavailable**. Check that the name and symbol remain visible for both BUY
   and SELL after closing a position. Only older trades without saved metadata
   or matching holdings fall back to a CMC ID. History needs no price request.

## Simulated trades (CG-028)

1. Open a coin from the dashboard. Sign in, select **Buy** and check the
   reference price, quote time and simulation notice. Enter `0.5`, check the
   estimated total and cancel. No trade should be recorded.
2. Repeat and select **Confirm buy**. Check the recorded unit price and total.
   The server uses its current quote, which can differ from the estimate.
   Select **View portfolio** to see your new holding and history.
3. From Holdings, select **Sell**. Try zero, a negative number and an amount
   greater than your balance. The quantity should remain editable. Use a
   decimal point and at most 12 whole digits and 16 fractional digits.
4. Sell part of the balance and then the remainder. The portfolio should
   update without a reload. The closed position leaves Holdings, and its
   trades keep their names and symbols in history.
5. On a slow connection, press confirm twice. Check for a single transaction
   POST. If a timeout leaves the result uncertain, check history before
   resubmitting. During a price outage, wait for the provider to recover.
   Check the same flow at 320px width.

## Premium watchlists (CG-034.4)

Use a disposable local Premium account with a verified plan. Creating a list
persists it and there is no delete-list action. Saving coins can use market
provider quota. For an isolated browser run with fixtures, use
`npm run test:e2e -- watchlist.spec.ts` from `frontend`.

1. Open `/watchlist`. Choose **New watchlist**, enter **Research** and
   select **Create**. Verify the empty list is selected. Try a blank name
   and check that Create stays disabled. Names allow up to 100 characters.
2. Follow **Browse market**, open Bitcoin and check the destination still
   says Research. Save Bitcoin. Choose My Watchlist and save it there too.
   Remove it from Research and confirm it remains in My Watchlist. Check
   the list ID in each coin request in the browser Network panel.
3. Reload. The default list opens and Research remains selectable. Repeat
   on a narrow screen. Sign out and check a different account cannot see
   these lists.
4. With five lists including the default, New watchlist is disabled.
   A list with 50 coins blocks another addition and still allows removal.
   Check the Free account boundary at 10 using the steps below.
5. For a UI-only downgrade check, start with 12 coins on the default list
   and a coin on Research. In DevTools Network, override the response for
   `/api/billing/entitlements` with the JSON below and reload. Extra lists
   disappear. Expect 12 of 10 and working removals. At 10 a new coin is
   still blocked. At 9 it can be added. Remove the override and reload.
   Research and its saved coin should return. This changes only the
   browser's plan response. Removals still change the local account.
6. Block the entitlement request and reload. Verify extra lists are hidden.
   Unblock it and choose **Retry plan check**. To verify actual server
   enforcement without changing a subscription use the backend integration
   test `PremiumLimitsAreAtomicAndDowngradePreservesLists`.

```json
{"data":{"plan":"Free","isPremium":false,"currentPeriodEndUtc":null,"cancelAtPeriodEnd":false,"canManageBilling":false}}
```

## Watchlist (CG-021)

Run `make up` from the repository root with the usual market API configuration. Use test accounts. Live saves validate the coin with CoinMarketCap and can use API quota.

1. While signed out, open `/watchlist` and check for the sign-in prompt. Visit `/coins/1` and use **Sign in to save**. Logging in should keep you on Bitcoin.
2. Select **Add to watchlist**. Verify the button changes to **Remove from watchlist**. On narrow screens the labels are **Save** and **Remove**. Open **Watchlist** from the main navigation, check the count, price, 24-hour change and timestamp. Reopen the watchlist to request prices again.
3. Reload and sign out. A different account should see only its own list. Sign back in with the first account and verify Bitcoin remains saved.
4. Open Bitcoin from the list and remove it on the coin page. Save it again and remove it from the list. Removing the last coin should show the empty state.
5. Save ten distinct coins. On an eleventh coin, verify the full message and **Manage watchlist** link. Remove one and check that the eleventh can now be saved.
6. With a saved coin, block `*/api/market/coins*` in browser developer tools and reload the watchlist. Verify removal remains available. Unblock requests and select **Try again** to recover. Repeat the main flow on a narrow screen.
