# CryptoGuide frontend

React and TypeScript frontend built with Vite. CryptoGuide is an educational cryptocurrency app with a simulated portfolio; it does not execute real trades.

CG-002 provides a CryptoGuide landing shell and responsive top navigation. Feature pages currently contain placeholders. Backend integration belongs to CG-003; the backend is not required to run this frontend yet.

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

## Formatting, linting and TypeScript

Prettier is configured in `.prettierrc.json` to use single quotes, no semicolons and LF line endings. Run `npm run format` to format the frontend. Generated output, dependencies, local files and the npm lockfile are excluded in `.prettierignore`. `eslint-config-prettier` disables ESLint rules that conflict with Prettier.

ESLint is configured in `eslint.config.js` for TypeScript and TSX files. It includes:

- Recommended JavaScript and TypeScript rules.
- React Hooks rules.
- React Refresh rules for Vite development.
- TanStack Router React recommended rules for route option ordering and focused router state subscriptions.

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

TanStack Router handles navigation using file-based routes in `src/routes/`. Each page has a `.lazy.tsx` route file that imports its component from `src/pages/`. The shared navigation and outlet are in `App.tsx`, mounted by `src/routes/__root.tsx`; unknown URLs display the lazy-loaded NotFound page. The Vite plugin generates `src/routeTree.gen.ts` when starting the dev server or bundling. Keep this generated file committed for TypeScript checks on fresh checkouts; do not edit it manually. It is excluded from ESLint and Prettier.

No persistent automated frontend test suite is configured yet. CG-002 was verified with temporary headless Edge checks at desktop (1440px) and mobile (320px) widths: all seven links work by click and keyboard, deep-link refresh works, active links and keyboard focus are visible, and the navigation wraps without horizontal overflow. Skip-to-content and NotFound recovery were also checked. See the backlog for acceptance evidence.

Keep `node_modules/`, `dist/` and credentials out of Git. Frontend environment variables exposed through Vite's `VITE_` prefix are visible to browser users; never put provider keys or other secrets in them.

Use the shared [conventional commit policy](../docs/Conventional_Commits.md) and [product backlog](../docs/CryptoGuide_Product_Backlog.md) for ticket scope.
