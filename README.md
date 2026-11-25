# File Streaming Monitor

Diploma project *Analysis of File Streaming Performance and Real-Time Monitoring in Client-Server Systems*
(Yaraslau Piatrovich, European Humanities University; supervisor Dmytro Kolesnykov).

A server delivers files over HTTP with byte ranges (pause, resume, video seeking) and records every delivery
as a transfer session with its metrics. Administrators watch the load live, analyse sessions and errors and
export the data for experiments in a web app; end users download and play files on Android.

| Part | Folder | Stack | Diploma criterion |
|---|---|---|---|
| Server (REST API) | [`server/`](server) | C#, ASP.NET Core, .NET 9, Docker | Backend |
| **API documentation** | [`docs/api/`](docs/api/README.md) | OpenAPI 3.0.3, Swagger UI, Redoc, Markdown | **API documentation** |
| **Admin web app (SPA)** | [`admin/`](admin/README.md) | React 18, TypeScript, Vite, React Router, Jotai | **Front-end** |
| Android client | [`android/`](android/README.md) | Kotlin, Jetpack Compose | Mobile client of the system |
| Tooling | [`tools/`](tools) | Python | Specification checks and generators (CI) |

## Quick start

Requirements: Docker Desktop; for the web app also Node.js 20+.

```bash
cp .env.example .env              # PowerShell: Copy-Item .env.example .env — then set ADMIN_TOKEN in .env
docker compose up --build         # server on http://localhost:8080

cd admin
npm install
npm run dev                       # admin web app on http://localhost:5173
```

* Health check: <http://localhost:8080/health> · catalog: <http://localhost:8080/api/files> (files from `data/files/`)
* API reference: <http://localhost:8080/docs> (Redoc) · <http://localhost:8080/swagger> (Swagger UI)
* Admin web app: <http://localhost:5173> — sign in with `ADMIN_TOKEN`

Without Docker: `dotnet run --project server/src/FileStreaming.Server` (requires the .NET 9 SDK).

**No keys or passwords are stored in the repository.** The administrator token is read from `.env` (ignored by
Git) or the `Admin__Token` environment variable; if it is not set, the server generates a temporary token at
start-up and prints it in the log.

## Where the documentation is

| What | Where |
|---|---|
| API documentation (index) | [`docs/api/README.md`](docs/api/README.md) |
| API specification | [`docs/api/reference/openapi.yaml`](docs/api/reference/openapi.yaml) |
| Getting Started · tutorials | [`docs/api/guides/`](docs/api/guides/getting-started.md) |
| API architecture overview | [`docs/api/concepts/architecture.md`](docs/api/concepts/architecture.md) |
| Front-end: build, run, requirement map | [`admin/README.md`](admin/README.md) |
| Front-end architecture, flows, stack | [`admin/docs/architecture.md`](admin/docs/architecture.md) |

## Tests and CI

| Part | Command |
|---|---|
| Server | `dotnet test server/FileStreaming.slnx` (xUnit: ranges, security, sessions, pagination, rate limit, contract with OpenAPI) |
| API docs | `npx @redocly/cli lint` · `python tools/check_openapi.py` · `python tools/generate_api_artifacts.py --check` |
| Admin web app | `cd admin && npm run lint && npm test && npm run e2e` |
| Android | `cd android && ./gradlew testDebugUnitTest` |

All of them run in GitHub Actions ([`.github/workflows/build.yml`](.github/workflows/build.yml)).
