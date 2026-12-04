# Admin SPA — architecture and design decisions

## 1. Architecture diagram

![Architecture](diagrams/architecture.png)

Source: [`diagrams/architecture.html`](diagrams/architecture.html).

## 2. Architecture approach

**Component-based React application with feature-sliced folders and a unidirectional data flow.**

| Layer              | Folder                                | Rule                                                                                                                              |
| ------------------ | ------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------- |
| App shell          | `src/app`                             | Providers, routes, route guard, error boundary, service wiring. Nothing else imports from here except `services.ts`.              |
| Layouts            | `src/layouts`                         | Page frames (`AppLayout` with navigation, `AuthLayout`).                                                                          |
| Pages (containers) | `src/pages/<page>`                    | One folder per route: loads data through hooks/services, keeps local UI state, composes design-kit components.                    |
| Features           | `src/features/<feature>`              | Business logic of a feature without UI: `sessionsQuery` (filter/sort/paginate, URL ⇄ filter), `useLiveMonitoring` (event stream). |
| Shared             | `src/shared/{api,ui,hooks,lib,state}` | API layer, design kit, generic hooks, pure helpers, global state. Shared code never imports pages or features.                    |
| Styles             | `src/styles` + `*.module.css`         | Design tokens (CSS variables, light and dark), global base styles; every component has its own CSS Module.                        |

Dependencies point downwards only (app → pages → features → shared). Pages are **lazy-loaded** with
`React.lazy`, so the sign-in page does not download the dashboard code (code splitting).

Micro frontends or Redux-style architectures were not used: one team, seven screens and one API do not need
independent deployment or an action log; the cost would be ceremony without benefit.

## 3. Routing

| Route           | Page (UX screen)                                                                     | Access                                                 |
| --------------- | ------------------------------------------------------------------------------------ | ------------------------------------------------------ |
| `/login`        | Sign in (W0)                                                                         | public; redirects to the requested page when signed in |
| `/`             | → `/dashboard`                                                                       | protected                                              |
| `/dashboard`    | Dashboard (W1)                                                                       | protected                                              |
| `/sessions`     | Sessions (W2); filter state in the query string `?q=&status=&sort=&dir=&page=&size=` | protected                                              |
| `/sessions/:id` | Session details (W3)                                                                 | protected                                              |
| `/statistics`   | Statistics (W4)                                                                      | protected                                              |
| `/files`        | Files (W5)                                                                           | protected                                              |
| `/settings`     | Monitoring & export (W6)                                                             | protected                                              |
| `*`             | Not found                                                                            | protected                                              |

`RequireAuth` wraps the protected layout route; without a token it redirects to `/login` and passes the
original location, which the sign-in page returns to.

## 4. State management

| Kind                    | Where              | Tool                                                                                      | Examples                                                                                                              |
| ----------------------- | ------------------ | ----------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------- |
| **Global client state** | `src/shared/state` | **Jotai** atoms in one store (`appStore`)                                                 | token and storage choice, sign-out reason, toasts, theme, live snapshot + connection status + 60-s throughput history |
| **Server data**         | page               | `useAsync` hook (loading / error / data, abort on unmount, keep old data while reloading) | sessions, statistics, files, monitoring switch                                                                        |
| **URL state**           | query string       | React Router `useSearchParams`                                                            | session search, status, sort, page, page size — shareable and survives reload                                         |
| **Local UI state**      | component          | `useState`                                                                                | form fields, validation errors, dialog open, menu open                                                                |

**Why Jotai.** The global state is a handful of independent values read by components that are far apart
(live status in the header and on the dashboard; toasts from anywhere) and written also from **non-React code**:
the HTTP error listener signs the user out, the event stream writes snapshots. Jotai atoms are typed, need no
boilerplate (no actions, reducers or slices), re-render only the components that read the changed atom, and the
store can be used outside React (`appStore.get/set`). Derived atoms (`isSignedInAtom`) act as selectors;
write-only atoms (`recordSnapshotAtom`, `pushToastAtom`) encapsulate updates.

**Why not a global cache for server data (Redux Toolkit Query, TanStack Query).** Each page needs its own
data once and refreshes it on a timer or after an action; there is no data shared between pages except the live
snapshot, which is pushed by the server. A 40-line `useAsync` hook covers loading, errors, cancellation and
reload. If pages start to share server data, TanStack Query is the planned replacement for `useAsync`.

## 5. API the client works with

All calls go through `HttpClient` (`src/shared/api/httpClient.ts`): base URL, `Authorization: Bearer`,
JSON, a 15-s timeout, Problem Details → `ApiError`, and global error listeners. `adminApi`
(`src/shared/api/adminApi.ts`) has one typed function per endpoint; TypeScript models in `types.ts` mirror the
OpenAPI schemas. The full contract is [`docs/api/reference/openapi.yaml`](../../docs/api/reference/openapi.yaml).

| Function                                     | Request                                                        | Response type                                   | Used by               |
| -------------------------------------------- | -------------------------------------------------------------- | ----------------------------------------------- | --------------------- |
| `verifyToken(token)`                         | `GET /api/admin/monitoring` with the candidate token           | `MonitoringSettings`                            | Sign in               |
| `listSessions({limit, offset, status})`      | `GET /api/admin/sessions?limit=1000`                           | `Session[]` + `X-Total-Count` → `Page<Session>` | Sessions              |
| `getSession(id)`                             | `GET /api/admin/sessions/{id}`                                 | `Session`                                       | Session details       |
| `getStats({from, to})`                       | `GET /api/admin/stats?from=&to=`                               | `Stats`                                         | Dashboard, Statistics |
| `getMonitoring()` / `setMonitoring(enabled)` | `GET` / `PUT /api/admin/monitoring` `{ "enabled": false }`     | `MonitoringSettings`                            | Settings              |
| `exportSessions(format)`                     | `GET /api/admin/export/sessions?format=csv\|json`              | `Blob` + file name from `Content-Disposition`   | Settings              |
| `listFiles()`                                | `GET /api/files`                                               | `FileItem[]`                                    | Files                 |
| `monitoringStreamUrl(token)`                 | `GET /api/admin/monitoring/stream?access_token=` (EventSource) | `snapshot` events with `MonitoringSnapshot`     | Layout (live)         |

Example — sessions page:

```http
GET /api/admin/sessions?limit=1000 HTTP/1.1
Authorization: Bearer ••••••••
```

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
X-Total-Count: 2

[{"id":"6f1c2d3e-4b5a-4c7d-8e9f-0a1b2c3d4e5f","fileName":"lecture-01.mp4","clientId":"c_4be1a09f3d27",
  "transferId":"dl-42","status":"completed","statusCode":200,"errorCode":null,"rangeStart":null,"rangeEnd":null,
  "bytesExpected":52428800,"bytesSent":52428800,"startedAt":"2026-11-24T11:59:54+00:00",
  "endedAt":"2026-11-24T12:00:19+00:00","durationMs":25000,"averageBytesPerSecond":2097152.0,"currentBytesPerSecond":0}, …]
```

Error example (token changed on the server) — handled globally, see §6:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "detail": "A valid administrator token is required: send 'Authorization: Bearer <token>'.",
  "code": "unauthorized"
}
```

**Why sessions are filtered in the browser.** The newest 1000 sessions (the API maximum per page) are loaded
once; search, status filter, sorting and paging then work instantly without new requests, and the filter is
kept in the URL. An experiment produces hundreds of sessions, so this fits; beyond 1000 the page would switch
to server paging with `offset` (the API already supports it).

## 6. Error handling and loading states

| Layer               | Mechanism                                                                                                                                                                    |
| ------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Rendering errors    | `ErrorBoundary` (around the whole app): logs the error, shows a recovery screen with _Reload_                                                                                |
| API errors — global | `http.onError` listener in `src/app/services.ts` (the interceptor): **401** → clear token, go to `/login` with the reason; **403, 429, 5xx, network, timeout** → error toast |
| API errors — page   | **404** → in-place not-found state (session details); **400** → field or form message (statistics period); any failed load → `ErrorState` with _Try again_                   |
| Live stream errors  | `EventSource` reconnects; the header shows _Reconnecting…_; every 10 s the hook checks the token and signs out on 401                                                        |
| Uncaught errors     | `window.onerror` / `unhandledrejection` → `logger`                                                                                                                           |
| Messages            | `describeError()`: what happened and what to do, no stack traces                                                                                                             |
| Logging             | `src/shared/lib/logger.ts`: console output with time and level + ring buffer of the last 100 entries (`window.__fsmLog.entries()` in the console)                            |

Every asynchronous operation has a loading state: skeleton tiles or rows for page loads, a spinner in buttons
(`Sign in`, `Refresh`, `Turn monitoring off`, `Download export`), a suspense skeleton while a lazy page loads,
and _Connecting… / Reconnecting…_ for the live stream.

## 7. User flows and navigation

### Navigation

![Navigation](diagrams/navigation.png)

### Flow: find failed sessions (with error handling)

![Sessions flow](diagrams/flow-sessions.png)

### Main user flows

| #   | Goal (user story)                               | Steps                                                                                                                |
| --- | ----------------------------------------------- | -------------------------------------------------------------------------------------------------------------------- |
| F1  | Sign in (US-6.5)                                | Open any page → redirected to sign-in → enter token → validated → checked on the server → back to the requested page |
| F2  | See the load now (US-4.1)                       | Dashboard: live tiles, throughput chart for the last minute, transfers in progress with progress bars                |
| F3  | Analyse a transfer (US-4.2)                     | Sessions → search / filter / sort → open a row → details; _transfer id_ link shows all requests of the same download |
| F4  | Find reliability problems (US-4.3)              | Statistics → choose a period (or _Last 24 hours_) → errors by type with explanations                                 |
| F5  | Run a baseline and export data (US-5.2, US-5.3) | Monitoring & export → turn monitoring off (confirmation) → run downloads → turn on → download CSV/JSON               |

## 8. Technology choices

| Need                   | Choice                                                                               | Why                                                                                                                                                                   | Alternatives                                                                                                                                                    |
| ---------------------- | ------------------------------------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Framework              | **React 18 + TypeScript**                                                            | Component model fits a design kit + pages; largest ecosystem for tables, testing and tooling; TypeScript gives typed API models (no `any`)                            | Angular — more structure than seven screens need (modules, DI, RxJS everywhere); Vue — equally suitable, React chosen for familiarity and the testing ecosystem |
| Bundler / dev server   | **Vite 8**                                                                           | Instant dev server, proxy to the API (no CORS setup), code splitting, CSS Modules out of the box                                                                      | Webpack / CRA — slower, CRA is deprecated                                                                                                                       |
| Routing                | **React Router 7** (`react-router-dom`)                                              | Nested layout routes, route guard, `useSearchParams` for URL state, lazy routes                                                                                       | TanStack Router — newer, smaller community                                                                                                                      |
| Global state           | **Jotai**                                                                            | See §4                                                                                                                                                                | Redux Toolkit — more boilerplate for six values; Zustand — similar, but Jotai's derived atoms fit the auth / live state better                                  |
| UI kit                 | **Own design kit** (`src/shared/ui`) on CSS Modules + design tokens                  | Implements the UX specification exactly (colours with checked contrast, status badges, 40-px controls), light and dark themes from one token set, no heavy dependency | MUI / Ant Design — would need overriding to match the specification, larger bundle                                                                              |
| Charts                 | Inline SVG `Sparkline`                                                               | One small chart does not justify a chart library                                                                                                                      | Recharts, Chart.js                                                                                                                                              |
| Live data              | Server-Sent Events (`EventSource`)                                                   | One-way server → client stream, automatic reconnect, works through the Vite proxy                                                                                     | WebSocket — two-way not needed                                                                                                                                  |
| Unit / component tests | **Vitest + Testing Library** (jsdom)                                                 | Same config as Vite, fast, tests behaviour the way a user sees it                                                                                                     | Jest — extra config for ESM/Vite                                                                                                                                |
| E2E tests              | **Playwright**                                                                       | Desktop and mobile projects, API mocked with `page.route`, traces                                                                                                     | Cypress — no mobile emulation project in one run                                                                                                                |
| Quality                | **ESLint** (typescript-eslint, react-hooks; `no-explicit-any: error`) + **Prettier** | Consistent style; CI fails on lint, format or type errors                                                                                                             | —                                                                                                                                                               |

## 9. Tests

| Test                                          | Type                               | What it checks                                                                                                                                                     |
| --------------------------------------------- | ---------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `src/shared/api/httpClient.test.ts`           | unit                               | Bearer header, query building, Problem Details → `ApiError` with `code`, global listener vs `silent`, network errors                                               |
| `src/features/sessions/sessionsQuery.test.ts` | unit                               | Search, status filter, sorting, paging, clamping, URL round-trip and rejection of invalid parameters                                                               |
| `src/shared/lib/validation.test.ts`           | unit                               | Token rules, statistics period rules                                                                                                                               |
| `src/shared/lib/format.test.ts`               | unit                               | Sizes, speeds, durations, percentages                                                                                                                              |
| `src/shared/ui/DataTable.test.tsx`            | component                          | Sorting by header, `aria-sort`, row activation by mouse and keyboard                                                                                               |
| `src/pages/login/LoginPage.test.tsx`          | component                          | Form validation, server rejection (401), successful sign-in stores the token and navigates                                                                         |
| `e2e/admin.spec.ts`                           | e2e (Playwright, desktop + mobile) | Sign-in validation → live dashboard; sessions search / filter / sort / details / not found; live stream reopened after an HTTP error; 401 → signed out with reason |

## 10. Accessibility and responsive layout

- Layout works from 360 px (phone) to desktop: the sidebar becomes a menu button under 900 px, tables hide
  secondary columns under 700 px, forms stack vertically.
- Keyboard: skip link, visible focus ring, sortable headers are buttons, table rows open with Enter, the
  confirmation dialog is a native modal `<dialog>` (focus trap, Esc).
- Screen readers: labels and `aria-describedby` for hints and errors, `aria-invalid`, `aria-sort`, `role="alert"`
  for errors, polite live regions for toasts and loading, progress bars with values, the chart has a text summary.
- Colours from the UX specification; status is shown as text + colour; dark theme with its own contrast-checked
  tokens; `prefers-reduced-motion` is respected.
