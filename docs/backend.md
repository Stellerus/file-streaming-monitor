# Back-end

The server is an ASP.NET Core application on .NET 9 (minimal APIs). It delivers files over HTTP with byte ranges,
records every delivery as a transfer session, keeps the session journal in SQLite through Entity Framework Core and
streams live metrics to the admin web app. The API is contract-first: [`openapi.yaml`](api/reference/openapi.yaml)
is written first, the endpoints implement it, and an integration test checks that every documented operation
exists ([`ContractTests.cs`](../server/tests/FileStreaming.Server.Tests/ContractTests.cs)).

## Layers

Four projects; references point inwards only, so the core does not know about HTTP, the file system or the database.

```text
FileStreaming.Server ─────────▶ FileStreaming.Application ──▶ FileStreaming.Domain
        │                              ▲
        └──▶ FileStreaming.Infrastructure ┘   (implements the ports of Application)
```

| Project | Responsibility | Main types |
|---|---|---|
| [`FileStreaming.Domain`](../server/src/FileStreaming.Domain) | The transfer session and its rules, no dependencies | `TransferSession` (state transitions, outcome rules), `FileNameRules`, `SessionStatus`, `ErrorCodes` |
| [`FileStreaming.Application`](../server/src/FileStreaming.Application) | Use cases and the real-time monitoring module; defines ports (interfaces) for everything external | `CatalogService`, `TransferTracker`, `SessionQueryService`, `ExportService`, `ThroughputSampler`, `SnapshotBuilder`, `MonitoringPipeline`, `HmacClientIdMasker`; ports `IFileStorage`, `ISessionJournal`, `IActiveSessionRegistry`, `ISnapshotFeed` |
| [`FileStreaming.Infrastructure`](../server/src/FileStreaming.Infrastructure) | Adapters for the ports | `FileSystemStorage`, `SqliteSessionJournal` + `SessionDbContext` (EF Core), `InMemoryActiveSessionRegistry`, `LiveFeed` |
| [`FileStreaming.Server`](../server/src/FileStreaming.Server) | HTTP: endpoints, security, error mapping, logging setup, hosting | `FileEndpoints`, `AdminEndpoints`, `Problems`, `UnexpectedExceptionHandler`, `AdminToken`, `RateLimits`, `MetricsTicker` |

How SOLID shows up in the code:

* **Single responsibility** — one use case per class; `TransferSession` owns the rules of a session, `TransferTracker`
  only coordinates journal, registry and counters; the HTTP layer only translates.
* **Open/closed** — export formats are `ISessionExportFormatter` implementations: a new format is a new class
  registered in DI, `ExportService` does not change. Processing of per-second metrics is extended through
  `IMetricsSampleObserver` in the same way.
* **Liskov substitution** — `SqliteSessionJournal` and `InMemorySessionJournal` are interchangeable behind
  `ISessionJournal` (`Persistence:Provider`); unit tests run the same use cases on the in-memory adapters.
* **Interface segregation** — the running sessions (`IActiveSessionRegistry`, in memory, hot path) and the history
  (`ISessionJournal`, database) are separate ports: counting the bytes of every block never touches the database,
  which is written once when a session starts and once when it ends. The real-time module asks for an early
  snapshot through the one-method port `ILiveUpdateTrigger`.
* **Dependency inversion** — Application declares the ports and Infrastructure implements them; time comes from
  `TimeProvider`, so tests control the clock.

## Database

| | |
|---|---|
| Engine | SQLite (one file, `data/db/sessions.db`; in containers the volume `server-db`) |
| Access | Entity Framework Core 9 (`Microsoft.EntityFrameworkCore.Sqlite`), `IDbContextFactory` |
| Schema | table `sessions` — [`SessionDbContext.cs`](../server/src/FileStreaming.Infrastructure/Persistence/SessionDbContext.cs); indexes by start time, by status + start time, by transfer id |
| Migrations | [`Persistence/Migrations`](../server/src/FileStreaming.Infrastructure/Persistence/Migrations), applied automatically at start-up |
| Why | The BA requires that session records survive a restart (NFR-08) and are exported for experiments (US-4.x); one file needs no separate database server and keeps the "one command" installation (NFR-15) |

At start-up the server applies migrations, switches SQLite to WAL mode and marks sessions that were left `active`
by a crash as `interrupted`. Updates of a finished session are single `UPDATE` statements (`ExecuteUpdateAsync`).

## Error handling

All errors leave the server as `application/problem+json` (RFC 9457) with a machine-readable `code`
([API docs: errors](api/guides/errors.md)).

* **Expected outcomes** (invalid parameter, unknown file or session, unsatisfiable range) are not exceptions: use
  cases return `Result<T>` with an `AppError`, and [`Problems.For`](../server/src/FileStreaming.Server/Problems.cs) maps
  the error kind to the status code in one place.
* **Unexpected failures** are exceptions and reach one global handler,
  [`UnexpectedExceptionHandler`](../server/src/FileStreaming.Server/Errors/UnexpectedExceptionHandler.cs): it logs the
  exception once with the request context and returns `500 server_error` without internal details. Requests the
  framework cannot bind become `400 validation_failed` through the same handler.
* Background work (`MetricsTicker`, metric observers) catches and logs per tick, so one failure does not stop the
  monitoring.

## Structured logging

* JSON console logs, one event per line, UTC timestamps, scopes included (`appsettings.json`); in containers they
  are collected by Docker (`docker compose logs server`) with rotation.
* Events are written with `LoggerMessage` source-generated methods with fixed event ids (1001 session started,
  1002 session ended, 1003 rejected, 2101 observer failure) and named properties: `SessionId`, `TransferId`,
  `FileName`, `Status`, `BytesSent`, `DurationMs`.
* Client ids never leave the server in clear: logs, API responses, exports and the live stream contain only the
  stable pseudonym `c_<12 hex>` written by `HmacClientIdMasker` (`CLIENT_ID_KEY`); only the journal keeps the id.

## Tests

| Project | Kind | What |
|---|---|---|
| [`FileStreaming.UnitTests`](../server/tests/FileStreaming.UnitTests) | Unit (xUnit, fake clock, in-memory adapters) | Session rules and transitions, file name rules, tracker, queries and statistics, export, monitoring sampler/snapshots/pipeline, masking, DI wiring |
| [`FileStreaming.Server.Tests`](../server/tests/FileStreaming.Server.Tests) | Integration (`WebApplicationFactory`, real SQLite) | Range delivery, security, pagination, rate limit, contract with OpenAPI |

Coverage is measured on the business logic (Domain + Application) with coverlet; CI fails below 70 %. CI run of
4 Dec 2026: **97.7 % of lines (305 of 312), 95.1 % of branches** — Domain 100 %, Application 97.2 %
([`coverage.runsettings`](../server/coverage.runsettings), [`tools/check_coverage.py`](../tools/check_coverage.py)).

```bash
dotnet test server/FileStreaming.slnx                                    # all tests
dotnet test server/tests/FileStreaming.UnitTests --settings server/coverage.runsettings --collect:"XPlat Code Coverage"
```

The coverage report is in the job summary of GitHub Actions (job `server`) and in the artifact `coverage-report`.

## Deployment

The system runs in containers ([containers.md](containers.md)). The public instance is prepared for a Linux VPS
with the same Compose file plus an HTTPS proxy ([deploy/README.md](../deploy/README.md)); CI validates the `public`
profile and the Caddy configuration. At the time of submission the public instance is not running yet.
