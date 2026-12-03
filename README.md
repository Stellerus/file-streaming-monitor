# File Streaming Monitor

Diploma project *Analysis of File Streaming Performance and Real-Time Monitoring in Client-Server Systems*
(Yaraslau Piatrovich, European Humanities University; supervisor Dmytro Kolesnykov).

A server delivers files over HTTP with byte ranges (pause, resume, video seeking) and records every delivery
as a transfer session with its metrics. Administrators watch the load live, analyse sessions and errors and
export the data for experiments in a web app; end users download and play files on Android.

| Part | Folder | Stack | Diploma criterion |
|---|---|---|---|
| **Server (REST API)** | [`server/`](server) | C#, ASP.NET Core, .NET 9, EF Core + SQLite | **Back-end** ([docs/backend.md](docs/backend.md)) |
| **Containers** | [`docker-compose.yml`](docker-compose.yml), `*/Dockerfile` | Docker, Docker Compose, nginx, Caddy | **Containerization** ([docs/containers.md](docs/containers.md)) |
| **API documentation** | [`docs/api/`](docs/api/README.md) | OpenAPI 3.0.3, Swagger UI, Redoc, Markdown | **API documentation** |
| **Admin web app (SPA)** | [`admin/`](admin/README.md) | React 18, TypeScript, Vite, React Router, Jotai | **Front-end** |
| Android client | [`android/`](android/README.md) | Kotlin, Jetpack Compose | Mobile client of the system |
| Tooling | [`tools/`](tools) | Python, Bash | Specification checks, generators, measurements (CI) |

## Quick start

Requirements: Docker (Docker Desktop on Windows/macOS, Docker Engine + Compose plugin on Linux).

```bash
cp .env.example .env              # PowerShell: Copy-Item .env.example .env — then set ADMIN_TOKEN in .env
docker compose up --build -d      # server and admin web app
docker compose ps                 # both services "healthy"
```

* Admin web app: <http://localhost:3000> — sign in with `ADMIN_TOKEN`
* API reference: <http://localhost:8080/docs> (Redoc) · <http://localhost:8080/swagger> (Swagger UI)
* Catalog: <http://localhost:8080/api/files> (files from `data/files/`) · health: <http://localhost:8080/health>
* Android client: server address `http://<computer IP>:8080` (emulator: `http://10.0.2.2:8080`)

Without Docker: `dotnet run --project server/src/FileStreaming.Server` (.NET 9 SDK) and
`cd admin && npm install && npm run dev` (Node.js 20+, web app on <http://localhost:5173>).

**No keys or passwords are stored in the repository.** The administrator token is read from `.env` (ignored by
Git) or the `Admin__Token` environment variable; if it is not set, the server generates a temporary token at
start-up and prints it in the log.

## Back-end: requirement map

| Claimed | Where | How to verify |
|---|---|---|
| Modern framework | ASP.NET Core 9 minimal APIs — [`server/src/FileStreaming.Server`](server/src/FileStreaming.Server) | `dotnet build server/FileStreaming.slnx` |
| Database + ORM | SQLite via EF Core 9 — [`Persistence/`](server/src/FileStreaming.Infrastructure/Persistence) (context, journal, migrations) | Download a file, `docker compose restart server`: the session is still listed in the web app |
| Layered architecture, SOLID | Domain → Application → Infrastructure → Server, one project per layer — [`server/src`](server/src), [docs/backend.md](docs/backend.md#layers) | Project references in the `.csproj` files point inwards only |
| API description | Contract-first OpenAPI 3.0.3 — [`openapi.yaml`](docs/api/reference/openapi.yaml), [online reference](https://stellerus.github.io/file-streaming-monitor/api/reference/) | <http://localhost:8080/swagger>; `ContractTests` check that the server implements every operation |
| Centralised error handling | `Result<T>` → [`Problems.cs`](server/src/FileStreaming.Server/Problems.cs); unexpected errors → [`UnexpectedExceptionHandler.cs`](server/src/FileStreaming.Server/Errors/UnexpectedExceptionHandler.cs) | `curl -i http://localhost:8080/api/files/missing.bin` → 404 `application/problem+json` with `code` |
| Structured logging | JSON console logs, `LoggerMessage` events with named properties — [`appsettings.json`](server/src/FileStreaming.Server/appsettings.json), [`TransferTracker.cs`](server/src/FileStreaming.Application/Sessions/TransferTracker.cs) | `docker compose logs server` after a download |
| Production deployment | Same Compose file + Caddy (HTTPS) — [`deploy/`](deploy/README.md) | Public instance (address in the submission email) |
| Unit tests ≥ 70 % of business logic | [`server/tests/FileStreaming.UnitTests`](server/tests/FileStreaming.UnitTests); threshold in CI | GitHub Actions → CI → job `server` → coverage summary; locally see [docs/backend.md](docs/backend.md#tests) |

## Containerization: requirement map

| Claimed | Where | How to verify |
|---|---|---|
| Dockerfile per service | [`server/Dockerfile`](server/Dockerfile), [`admin/Dockerfile`](admin/Dockerfile) | `docker compose build` |
| `.dockerignore` | [`server/Dockerfile.dockerignore`](server/Dockerfile.dockerignore) (allow-list), [`admin/.dockerignore`](admin/.dockerignore), [`.dockerignore`](.dockerignore) | Build log: small context transfer |
| `docker-compose.yml` | [`docker-compose.yml`](docker-compose.yml) | `docker compose up --build -d`, `docker compose ps` → healthy |
| `.env.example` | [`.env.example`](.env.example) — every variable with default and comment | `docker compose config` |
| Image descriptions (purpose, base and why, size, optimisations) | [docs/containers.md → Images](docs/containers.md#images) | `docker image ls file-streaming-monitor/*` |
| Container descriptions (role, ports, volumes, env, health check, limits) | [docs/containers.md → Containers](docs/containers.md#containers) | `docker inspect`, `docker stats --no-stream` |
| Environment variables | [docs/containers.md → Environment variables](docs/containers.md#environment-variables) | — |
| Architecture diagram | [docs/containers.md → Architecture](docs/containers.md#architecture) | — |
| Minimum RAM/CPU | [docs/containers.md → Minimum host resources](docs/containers.md#minimum-host-resources) | — |
| Build time, sizes before/after optimisation, cold start | [docs/containers.md → Measurements](docs/containers.md#measurements), [`tools/measure_containers.sh`](tools/measure_containers.sh), [`server/Dockerfile.baseline`](server/Dockerfile.baseline) | GitHub Actions → CI → job `containers` → summary; locally `bash tools/measure_containers.sh` |

## Where the documentation is

| What | Where |
|---|---|
| API documentation (index) | [`docs/api/README.md`](docs/api/README.md) |
| API specification | [`docs/api/reference/openapi.yaml`](docs/api/reference/openapi.yaml) · online: [Redoc on GitHub Pages](https://stellerus.github.io/file-streaming-monitor/api/reference/) |
| Getting Started · tutorials | [`docs/api/guides/`](docs/api/guides/getting-started.md) |
| API architecture overview | [`docs/api/concepts/architecture.md`](docs/api/concepts/architecture.md) |
| Back-end: layers, database, errors, logging, tests | [`docs/backend.md`](docs/backend.md) |
| Containers: images, containers, variables, measurements | [`docs/containers.md`](docs/containers.md) |
| Public instance (deployment) | [`deploy/README.md`](deploy/README.md) |
| Front-end: build, run, requirement map | [`admin/README.md`](admin/README.md) |
| Front-end architecture, flows, stack | [`admin/docs/architecture.md`](admin/docs/architecture.md) |

## Tests and CI

| Part | Command |
|---|---|
| Server | `dotnet test server/FileStreaming.slnx` (unit tests of the business logic with coverage; integration tests: ranges, security, sessions, pagination, rate limit, contract with OpenAPI) |
| Containers | `docker compose config --quiet` · `bash tools/measure_containers.sh` |
| API docs | `npx @redocly/cli lint` · `python tools/check_openapi.py` · `python tools/generate_api_artifacts.py --check` |
| Admin web app | `cd admin && npm run lint && npm test && npm run e2e` |
| Android | `cd android && ./gradlew testDebugUnitTest` |

All of them run in GitHub Actions ([`.github/workflows/build.yml`](.github/workflows/build.yml)).
