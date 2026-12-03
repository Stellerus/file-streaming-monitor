# Admin web app (front-end)

Single-page application for the administrator and researcher of the File Streaming Monitor server: live load,
transfer sessions, error statistics, the monitoring switch for baseline experiments and data export.

**Stack:** React 18 · TypeScript · Vite · React Router · Jotai · own design kit (CSS Modules, light/dark) ·
Vitest + Testing Library · Playwright · ESLint + Prettier.

- Architecture, state management, API, user flows, technology choices: **[docs/architecture.md](docs/architecture.md)**
- API used by the app: [../docs/api/reference/openapi.yaml](../docs/api/reference/openapi.yaml) and the
  [API documentation](../docs/api/README.md)

## Build and run

**In a container** (with the server, no Node.js needed): repository root, `docker compose up --build -d`, then
<http://localhost:3000>. The image ([`Dockerfile`](Dockerfile)) builds the app and serves it with nginx, which also
proxies `/api` to the server ([`nginx/default.conf.template`](nginx/default.conf.template),
[docs/containers.md](../docs/containers.md)).

**For development:** Node.js 26 LTS (also works: 24.15+ or 22.22.2+) (`node -v`; the range comes from Vitest and jsdom, see `engines` in `package.json`), the server running on `http://localhost:8080`
(repository root: `docker compose up --build -d server`).

```bash
cd admin
npm install
npm run dev            # http://localhost:5173 — /api is proxied to http://localhost:8080
```

Sign in with the administrator token: the value of `ADMIN_TOKEN` in the server's `.env`, or the temporary token
the server prints in its log when `ADMIN_TOKEN` is empty. No token or password is stored in the code.

| Command                                              | What it does                                                                                                                                                   |
| ---------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `npm run build`                                      | Type check + production build into `dist/`                                                                                                                     |
| `npm run preview`                                    | Serve the production build on http://localhost:4173 (with the same API proxy)                                                                                  |
| `npm test`                                           | Unit and component tests (Vitest)                                                                                                                              |
| `npx playwright install chromium` then `npm run e2e` | End-to-end tests (desktop + mobile; the API is mocked)                                                                                                         |
| `npm run lint` / `npm run format:check`              | ESLint / Prettier                                                                                                                                              |
| `npm run mock-api`                                   | Prism mock server from the OpenAPI file on port 8080 (work without the real server); Prism is fetched with npx on first use, so it is not a project dependency |

Another API address: `API_PROXY_TARGET=http://192.168.1.20:8080 npm run dev` (see `.env.example`).

## Where the front-end requirements are implemented

| Requirement                                | Where                                                                                                                                                                                                              |
| ------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| SPA with a modern framework                | React 18 + TypeScript, Vite (`package.json`, `vite.config.ts`)                                                                                                                                                     |
| Architecture diagram, approach             | [docs/architecture.md §1–2](docs/architecture.md#1-architecture-diagram)                                                                                                                                           |
| API documentation the client uses          | [docs/architecture.md §5](docs/architecture.md#5-api-the-client-works-with) + `../docs/api`                                                                                                                        |
| User flows / navigation diagram            | [docs/architecture.md §7](docs/architecture.md#7-user-flows-and-navigation)                                                                                                                                        |
| Tech stack justification                   | [docs/architecture.md §8](docs/architecture.md#8-technology-choices)                                                                                                                                               |
| Components (UI elements)                   | `src/shared/ui/` — Button, TextField, Select, Checkbox, Card, DataTable, Pagination, StatusBadge, ProgressBar, StatTile, Sparkline, Skeleton, ErrorState/EmptyState, ToastHost, ConfirmDialog, PageHeader, Spinner |
| Containers / pages                         | `src/pages/*` — login, dashboard, sessions, session-details, statistics, files, settings, not-found                                                                                                                |
| Services / hooks                           | `src/shared/api` (HttpClient, adminApi, types), `src/app/services.ts`, `src/shared/hooks` (useAsync, useInterval), `src/features` (sessionsQuery, useLiveMonitoring)                                               |
| Layout components                          | `src/layouts/AppLayout.tsx`, `AuthLayout.tsx`                                                                                                                                                                      |
| Routing (8 routes, guard, lazy pages)      | `src/app/routes.tsx`, `src/app/RequireAuth.tsx`                                                                                                                                                                    |
| Local + global state                       | `useState` / URL params in pages; Jotai atoms in `src/shared/state` (why: [§4](docs/architecture.md#4-state-management))                                                                                           |
| Typed data interfaces                      | `src/shared/api/types.ts` (= OpenAPI schemas); no `any` (`@typescript-eslint/no-explicit-any: error`)                                                                                                              |
| Centralised requests                       | `src/shared/api/httpClient.ts` (fetch wrapper)                                                                                                                                                                     |
| Forms + validation                         | Sign in (`pages/login`, rules in `shared/lib/validation.ts`), statistics period (`pages/statistics`), export format (`pages/settings`)                                                                             |
| Tables / lists, filtering, search, sorting | Sessions (search, status, sort, pages, URL state), Files (search, type, sort), Statistics (errors by type)                                                                                                         |
| Responsive layout                          | CSS Modules media queries; checked at 1280 px and on Pixel 7 (e2e `mobile` project)                                                                                                                                |
| Global error handler                       | `ErrorBoundary.tsx`, `http.onError` interceptor in `app/services.ts`, `window` error handlers in `main.tsx`                                                                                                        |
| Clear messages (toast / dialog)            | `ToastHost`, `ErrorState`, `describeError()`                                                                                                                                                                       |
| 401 / 403 / 404 / 500                      | 401 → sign out + reason; 403/5xx → toast; 404 → in-place not-found ([§6](docs/architecture.md#6-error-handling-and-loading-states))                                                                                |
| Skeleton / loading states                  | `Skeleton`, `SkeletonTiles`, button spinners, live status                                                                                                                                                          |
| Logging                                    | `src/shared/lib/logger.ts`                                                                                                                                                                                         |
| ESLint + Prettier                          | `eslint.config.js`, `.prettierrc.json`                                                                                                                                                                             |
| Unit tests (≥ 3)                           | `httpClient`, `sessionsQuery`, `validation`, `format`, `DataTable`, `LoginPage` (`*.test.ts(x)`)                                                                                                                   |
| E2E tests (1–2)                            | `e2e/admin.spec.ts` — 3 scenarios × desktop + mobile                                                                                                                                                               |
| No secrets in code                         | token entered at sign-in, kept in `sessionStorage` (or `localStorage` on request)                                                                                                                                  |

### Beyond the minimum

- **Advanced architecture:** feature-sliced folders, lazy-loaded routes (code splitting), route guard.
- **Reactive state:** Jotai atoms with derived (selector) and write-only (action) atoms; live Server-Sent Events
  stream feeding global state.
- **Advanced UI/UX:** own design kit, dark/light theme, data visualisation (live throughput chart, error bars),
  accessibility (labels, ARIA, keyboard, contrast, reduced motion).

## Folder structure

```text
admin/
├── docs/                    architecture.md + diagrams
├── e2e/                     Playwright tests and API mocks
├── public/                  favicon
└── src/
    ├── app/                 App, routes, RequireAuth, ErrorBoundary, services (HTTP client + interceptor)
    ├── layouts/             AppLayout, AuthLayout
    ├── pages/               one folder per route (page + CSS Module + tests)
    ├── features/            sessions (query logic), live (event stream hook)
    ├── shared/
    │   ├── api/             HttpClient, ApiError, adminApi, types
    │   ├── hooks/           useAsync, useInterval
    │   ├── lib/             format, validation, logger
    │   ├── state/           Jotai atoms: auth, toasts, theme, live
    │   └── ui/              design kit components
    ├── styles/              tokens.css (light/dark), global.css
    └── test/                test setup
```
