# Authentication and security

## Who needs to authenticate

| Endpoints | Access |
|---|---|
| `GET /health`, `GET /api/files`, `GET /api/files/{name}`, `GET /api/files/{name}/content` | Public. The catalog contains only files the operator put into `data/files`. |
| `GET/PUT /api/admin/*` | Administrator token required. |

There are no user accounts: the project has one administrator role (BA user story US-6.5; multiple roles,
US-4.5, are out of scope).

## The administrator token

* **Where it comes from.** The server reads `Admin:Token` from its configuration — in Docker Compose the
  variable `ADMIN_TOKEN` in `.env`, otherwise the environment variable `Admin__Token`.
* **If it is not set**, the server generates a random 128-bit token at start-up and writes it to the log
  (`Temporary administrator token for this run: …`). It changes on every restart.
* **Never in the repository.** `.env` is ignored by Git; `.env.example` contains an empty value only.
* **Comparison** uses a constant-time comparison (`CryptographicOperations.FixedTimeEquals`), so response time
  does not reveal how much of a guess was right.

### Sending the token

Preferred — the `Authorization` header:

```http
GET /api/admin/stats HTTP/1.1
Host: localhost:8080
Authorization: Bearer my-long-random-token
```

Only for clients that cannot set headers (browser `EventSource` for the live stream) — the query parameter:

```text
GET /api/admin/monitoring/stream?access_token=my-long-random-token
```

> **Security warning.** Query strings end up in browser history, proxy logs and server access logs. Use
> `access_token` only for the event stream and only over HTTPS outside a local test setup.

### Failures

| Situation | Response | What to do |
|---|---|---|
| No token, wrong scheme, wrong token | `401` `unauthorized`, header `WWW-Authenticate: Bearer` | Send `Authorization: Bearer <token>`; check the value in `.env` or the server log |
| Token changed on the server while a client is signed in | `401` on the next request | Sign in again (the admin web app does this automatically) |
| Too many requests | `429` `rate_limited`, `Retry-After` | Wait the given seconds |

## Recommendations for operators

1. **Use a long random token** — at least 32 characters, e.g. `openssl rand -hex 16`.
2. **Use HTTPS outside the test network.** The server itself speaks plain HTTP (local experiments, BA AC-5).
   For any other deployment put a reverse proxy with TLS 1.2+ in front of it (NFR-09); otherwise the token
   travels in clear text.
3. **Rotate the token** by changing `ADMIN_TOKEN` and restarting the container; all signed-in clients get `401`.
4. **Keep the token out of shared places**: chat messages, screenshots, shell history
   (`export TOKEN=…` in a script file rather than typing it into commands that are logged).
5. **Browser storage.** The admin web app keeps the token in `sessionStorage` (cleared when the tab closes);
   “Remember on this device” uses `localStorage` and is meant for a personal computer only.

## What is protected by design

| Threat | Protection |
|---|---|
| Reading files outside the storage folder | Bare file names only; the resolved path must be inside the folder (tests `Path_traversal_and_hidden_files_are_rejected`) |
| Reading hidden files (`.env`, `.gitkeep`) | Names starting with a dot are rejected and not listed |
| Guessing the token | Constant-time comparison + rate limit of 300 admin requests per minute per IP |
| Malformed `Range` headers | Ignored (whole file) — never an exception |
| Leaking internals in errors | Problem Details with a short `detail`; no stack traces |
