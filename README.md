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
| **Real-time monitoring** | [`server/src/FileStreaming.Application/Monitoring`](server/src/FileStreaming.Application/Monitoring), [`admin/src/pages/dashboard`](admin/src/pages/dashboard) | Server-Sent Events, sliding windows, React | **Real-time analytics** ([docs/realtime.md](docs/realtime.md)) |
| **API documentation** | [`docs/api/`](docs/api/README.md) | OpenAPI 3.0.3, Swagger UI, Redoc, Markdown | **API documentation** |
| **Admin web app (SPA)** | [`admin/`](admin/README.md) | React 18, TypeScript, Vite, React Router, Jotai | **Front-end** |
| Android client | [`android/`](android/README.md) | Kotlin, Jetpack Compose | Mobile client of the system |
| Tooling | [`tools/`](tools) | Python, Bash | Specification checks, generators, measurements (CI) |

## Quick start

Requirements: Docker (Docker Desktop on Windows/macOS, Docker Engine + Compose plugin on Linux).

```bash
cp .env.example .env              # PowerShell: Copy-Item .env.example .env; then set ADMIN_TOKEN in .env
# put a few test files into data/files/ (the catalog), e.g. a video of 100–200 MB
docker compose up --build -d      # server and admin web app
docker compose ps                 # both services "healthy"
```

* Admin web app: <http://localhost:3000>, sign in with `ADMIN_TOKEN`
* API reference: <http://localhost:8080/docs> (Redoc) · <http://localhost:8080/swagger> (Swagger UI)
* Catalog: <http://localhost:8080/api/files> (files from `data/files/`) · health: <http://localhost:8080/health>
* Android client: server address `http://<computer IP>:8080` (emulator: `http://10.0.2.2:8080`)

Without Docker: `dotnet run --project server/src/FileStreaming.Server` (.NET 9 SDK; the launch profile in
`Properties/launchSettings.json` sets port 8080 and the `data/` folders of the repository) and
`cd admin && npm install && npm run dev` (Node.js 26 LTS, web app on <http://localhost:5173>).

Commands in this README use `curl -o NUL` (Windows); on Linux and macOS write `curl -o /dev/null`. In PowerShell
call `curl.exe`, not the `curl` alias.

Licence: all rights reserved (diploma project; no licence for reuse is granted).

**No keys or passwords are stored in the repository.** The administrator token is read from `.env` (ignored by
Git) or the `Admin__Token` environment variable; if it is not set, the server generates a temporary token at
start-up and prints it in the log.

## Back-end: requirement map

| Claimed | Where | How to verify |
|---|---|---|
| Modern framework | ASP.NET Core 9 minimal APIs: [`server/src/FileStreaming.Server`](server/src/FileStreaming.Server) | `dotnet build server/FileStreaming.slnx` |
| Database + ORM | SQLite via EF Core 9: [`Persistence/`](server/src/FileStreaming.Infrastructure/Persistence) (context, journal, migrations) | Download a file, `docker compose restart server`: the session is still listed in the web app |
| Layered architecture, SOLID | Domain → Application → Infrastructure → Server, one project per layer: [`server/src`](server/src), [docs/backend.md](docs/backend.md#layers) | Project references in the `.csproj` files point inwards only |
| API description | Contract-first OpenAPI 3.0.3: [`openapi.yaml`](docs/api/reference/openapi.yaml), [online reference](https://stellerus.github.io/file-streaming-monitor/api/reference/) | <http://localhost:8080/swagger>; `ContractTests` check that the server implements every operation |
| Centralised error handling | `Result<T>` → [`Problems.cs`](server/src/FileStreaming.Server/Problems.cs); unexpected errors → [`UnexpectedExceptionHandler.cs`](server/src/FileStreaming.Server/Errors/UnexpectedExceptionHandler.cs) | `curl -i http://localhost:8080/api/files/missing.bin` → 404 `application/problem+json` with `code` |
| Structured logging | JSON console logs, `LoggerMessage` events with named properties: [`appsettings.json`](server/src/FileStreaming.Server/appsettings.json), [`TransferTracker.cs`](server/src/FileStreaming.Application/Sessions/TransferTracker.cs) | `docker compose logs server` after a download |
| Production deployment | Prepared: the same Compose file + Caddy (HTTPS), ports bound to the host, step-by-step guide in [`deploy/`](deploy/README.md); the Compose profile and the Caddy configuration are validated in CI | **Not running yet at the time of submission**; the public address will be sent separately once the VPS is up. Locally: `docker compose --profile public config` |
| Unit tests ≥ 70 % of business logic | [`server/tests/FileStreaming.UnitTests`](server/tests/FileStreaming.UnitTests); threshold in CI; measured 97.7 % of lines, 95.1 % of branches | GitHub Actions → CI → job `server` → coverage summary; locally see [docs/backend.md](docs/backend.md#tests) |

## Containerization: requirement map

| Claimed | Where | How to verify |
|---|---|---|
| Dockerfile per service | [`server/Dockerfile`](server/Dockerfile), [`admin/Dockerfile`](admin/Dockerfile) | `docker compose build` |
| `.dockerignore` | [`server/Dockerfile.dockerignore`](server/Dockerfile.dockerignore) (allow-list), [`admin/.dockerignore`](admin/.dockerignore), [`.dockerignore`](.dockerignore) | Build log: small context transfer |
| `docker-compose.yml` | [`docker-compose.yml`](docker-compose.yml) | `docker compose up --build -d`, `docker compose ps` → healthy |
| `.env.example` | [`.env.example`](.env.example): every variable with default and comment | `docker compose config` |
| Image descriptions (purpose, base and why, size, optimisations) | [docs/containers.md → Images](docs/containers.md#images) | `docker image ls --filter "reference=file-streaming-monitor/*"` |
| Container descriptions (role, ports, volumes, env, health check, limits, user) | [docs/containers.md → Containers](docs/containers.md#containers); explicit `USER` in both Dockerfiles; health check and reduced capabilities for `proxy` | `docker inspect`, `docker stats --no-stream`; CI starts the `public` profile until `proxy` is healthy |
| Image versioning (no `latest`), pinned base images, rollback | [docs/containers.md → Versions](docs/containers.md#versions); `IMAGE_TAG=1.0.0` in [`.env.example`](.env.example); `ARG …_VERSION` in the Dockerfiles | `docker image ls --filter "reference=file-streaming-monitor/*"` → tag `1.0.0`; label `org.opencontainers.image.version` checked in CI |
| Environment variables | [docs/containers.md → Environment variables](docs/containers.md#environment-variables) | — |
| Architecture diagram | [docs/containers.md → Architecture](docs/containers.md#architecture) | — |
| Minimum RAM/CPU | [docs/containers.md → Minimum host resources](docs/containers.md#minimum-host-resources) | — |
| Build time, sizes before/after optimisation, cold start | [docs/containers.md → Measurements](docs/containers.md#measurements), [`tools/measure_containers.sh`](tools/measure_containers.sh), [`server/Dockerfile.baseline`](server/Dockerfile.baseline) | GitHub Actions → CI → job `containers` → summary; locally `bash tools/measure_containers.sh` |
| Suggestions not implemented, with reasons (network split, `/metrics`, dev/prod files) | [docs/containers.md → Not done, and why](docs/containers.md#not-done-and-why) | — |

## Real-time analytics: requirement map

Full description: [docs/realtime.md](docs/realtime.md).

| Claimed | Where | How to verify |
|---|---|---|
| Real events in near real time: bytes sent, session started, session ended, all from real downloads; a started or ended transfer is pushed at once | [`FileEndpoints.cs`](server/src/FileStreaming.Server/FileEndpoints.cs), [`CountingStream.cs`](server/src/FileStreaming.Server/Http/CountingStream.cs), [`TransferTracker.cs`](server/src/FileStreaming.Application/Sessions/TransferTracker.cs), [`LiveSnapshots.cs`](server/src/FileStreaming.Application/Monitoring/LiveSnapshots.cs) | Start a download (`curl -o NUL --limit-rate 5M http://localhost:8080/api/files/<file>/content`): it appears on <http://localhost:3000> at once; unit test `A_started_or_ended_session_is_published_at_once_without_waiting_for_the_next_tick` |
| Full event path documented (source → backend → channel → UI) | [docs/realtime.md → Event path](docs/realtime.md#event-path) | Diagram and step table with files |
| Real-time data and target delay with reasoning (≤ 1 s, BA K3/NFR-06) | [docs/realtime.md → What is real-time](docs/realtime.md#what-is-real-time-and-how-fast) | — |
| Event source and transfer format | [docs/realtime.md → Transfer format](docs/realtime.md#transfer-format), [OpenAPI `streamMonitoring`](docs/api/reference/openapi.yaml), [`MonitoringSnapshot`](docs/api/schemas/MonitoringSnapshot.schema.json) | `curl -N -H "Authorization: Bearer <token>" http://localhost:8080/api/admin/monitoring/stream` |
| Real-time delivery channel (SSE) with `retry` and event `id` | [`AdminEndpoints.cs`](server/src/FileStreaming.Server/AdminEndpoints.cs) (`StreamAsync`), [`LiveFeed.cs`](server/src/FileStreaming.Infrastructure/Live/LiveFeed.cs) | Same curl command; integration test `Live_stream_sends_a_snapshot_event_at_once` |
| Processing as events arrive: counting, per-session speed, sliding windows 5 s / 60 s (average, peak, p95, concurrency, outcomes, error rate) | [`Application/Monitoring`](server/src/FileStreaming.Application/Monitoring): [`TransferCounters`](server/src/FileStreaming.Application/Monitoring/TransferCounters.cs), [`ThroughputSampler`](server/src/FileStreaming.Application/Monitoring/ThroughputSampler.cs), [`SlidingWindowAggregator`](server/src/FileStreaming.Application/Monitoring/SlidingWindowAggregator.cs) | Windows table on the dashboard; unit tests `SlidingWindowAggregatorTests`, `ThroughputSamplerTests` |
| Processing isolated in a dedicated module; layered ingestion → processing → storage → serving | [`Application/Monitoring`](server/src/FileStreaming.Application/Monitoring), [`MonitoringPipeline`](server/src/FileStreaming.Application/Monitoring/LiveSnapshots.cs) | [docs/realtime.md → Architecture](docs/realtime.md#architecture-ingestion-processing-storage-serving) |
| API for the current state | `GET /api/admin/monitoring/snapshot` (latest live snapshot as JSON), `GET /api/admin/stats`, `GET /api/admin/sessions?status=active`, first event of the stream | <http://localhost:8080/swagger> |
| Dynamic visualisation without reload; message on lost connection (no stale values shown as live) | [`DashboardPage.tsx`](admin/src/pages/dashboard/DashboardPage.tsx), [`useLiveMonitoring.ts`](admin/src/features/live/useLiveMonitoring.ts), [`AppLayout.tsx`](admin/src/layouts/AppLayout.tsx) | `docker compose restart server` while the dashboard is open: "Reconnecting…" with a banner, then "Live" |
| Stream security: token, access limits, pseudonymised personal data in the stream, API, export and logs | [`AdminTokenFilter.cs`](server/src/FileStreaming.Server/Security/AdminTokenFilter.cs), [`RateLimits.cs`](server/src/FileStreaming.Server/Security/RateLimits.cs), [`ClientIdMasker.cs`](server/src/FileStreaming.Application/Privacy/ClientIdMasker.cs), [`SessionMapper.cs`](server/src/FileStreaming.Application/Sessions/SessionMapper.cs) | Download with `-H "X-Client-Id: test"`: dashboard, sessions and export show `c_…`, never `test`; integration test `Client_id_sent_by_a_client_never_appears_in_admin_responses` |
| Fault tolerance: reconnection (also after a 502 during a server restart and after a silent connection), slow clients, failing steps, clean restart | [docs/realtime.md → Fault tolerance](docs/realtime.md#fault-tolerance), [`reconnect.ts`](admin/src/features/live/reconnect.ts) | `docker compose restart server` with the dashboard open; e2e test *the dashboard opens a new live stream by itself…*; unit test `Observers_receive_every_sample_and_a_failing_one_does_not_stop_the_pipeline` |
| Technology choices, scaling | [docs/realtime.md → Technology choices](docs/realtime.md#technology-choices), [Scaling](docs/realtime.md#scaling) | — |
| Low latency for many clients (measured) | [`tools/sse_latency.py`](tools/sse_latency.py) in CI: 100 clients, delivery latency and event-to-client time | GitHub Actions → CI → job `containers` → summary "Live stream latency" |

## Where the documentation is

| What | Where |
|---|---|
| API documentation (index) | [`docs/api/README.md`](docs/api/README.md) |
| API specification | [`docs/api/reference/openapi.yaml`](docs/api/reference/openapi.yaml) · online: [Redoc on GitHub Pages](https://stellerus.github.io/file-streaming-monitor/api/reference/) |
| Getting Started · tutorials | [`docs/api/guides/`](docs/api/guides/getting-started.md) |
| API architecture overview | [`docs/api/concepts/architecture.md`](docs/api/concepts/architecture.md) |
| Back-end: layers, database, errors, logging, tests | [`docs/backend.md`](docs/backend.md) |
| Containers: images, containers, variables, measurements | [`docs/containers.md`](docs/containers.md) |
| Real-time analytics: events, path, processing, delivery, measurements | [`docs/realtime.md`](docs/realtime.md) |
| Public instance (deployment) | [`deploy/README.md`](deploy/README.md) |
| Front-end: build, run, requirement map | [`admin/README.md`](admin/README.md) |
| Front-end architecture, flows, stack | [`admin/docs/architecture.md`](admin/docs/architecture.md) |

## Tests and CI

| Part | Command |
|---|---|
| Server | `dotnet test server/FileStreaming.slnx` (unit tests of the business logic with coverage; integration tests: ranges, security, sessions, pagination, rate limit, contract with OpenAPI) |
| Containers | `docker compose config --quiet` · `bash tools/measure_containers.sh` |
| Live stream latency | `python tools/sse_latency.py --url http://localhost:3000 --token <token> --clients 100` |
| API docs | `npx @redocly/cli lint` · `python tools/check_openapi.py` · `python tools/generate_api_artifacts.py --check` |
| Admin web app | `cd admin && npm run lint && npm test && npm run e2e` |
| Android | `cd android && ./gradlew testDebugUnitTest` |

All of them run in GitHub Actions ([`.github/workflows/build.yml`](.github/workflows/build.yml)).
