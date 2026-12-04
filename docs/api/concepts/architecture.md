# Architecture overview

How the API fits into the system, which modules serve which resources, and how a request flows through
the server. Diagram sources are Mermaid files in [`diagrams/`](diagrams) (rendered PNGs next to them).

## 1. System context

![System context](diagrams/context.png)

| Actor / system | Uses the API for | Endpoints |
|---|---|---|
| Android client (mobile user) | Browse files, download with resume, stream video | `/health`, `/api/files`, `/api/files/{name}`, `/api/files/{name}/content` |
| Admin web app (administrator) | Live load, sessions, error statistics, monitoring switch, export | `/api/admin/*` |
| Scripts, curl, Postman (researcher) | Experiments, data export | all |
| `tc netem` (experiments only) | Emulates bandwidth, delay and loss on the server host | — |

The server runs in a container next to the admin web app (Docker Compose, [containers](../../containers.md)).
Files come from a mounted folder; sessions are stored in SQLite and exported for analysis
(`/api/admin/export/sessions`).

## 2. Resources and modules

| Resource | Operations | Server module | Notes |
|---|---|---|---|
| **Health** | `GET /health` | `FileEndpoints` | Liveness for Docker and for client address checks |
| **File** (catalog item) | list, get | `FileEndpoints`, `CatalogService` | Name validation blocks path traversal; MIME type from the extension |
| **File content** | get whole / byte range | `FileEndpoints`, `CountingStream` | RFC 9110 ranges; `ETag` + `If-Range` for safe resume |
| **Session** (one delivery) | list (paged), get | `TransferTracker`, `SessionQueryService`, `SqliteSessionJournal` | Created by every content request while monitoring is on |
| **Statistics** | get for a period | `SessionQueryService.StatsAsync` | Error rate and errors by `code` |
| **Monitoring** | get, set; current snapshot; live stream | `MonitoringSwitch`, `MonitoringPipeline`, `LiveFeed`, `MetricsTicker` | SSE snapshot every second and at once when a transfer starts or ends |
| **Export** | CSV / JSON | `ExportService`, `AdminEndpoints` | File download with `Content-Disposition` |

### Server components

![Components](diagrams/components.png)

The server is split into four projects (layers); arrows show calls at run time. At compile time Application knows
only interfaces, which Infrastructure implements — see [back-end architecture](../../backend.md#layers).

Cross-cutting parts:

* **Problem Details everywhere.** Use cases return expected failures as results, which `Problems.For` maps to a
  status and a stable `code`; `UseExceptionHandler` (one global handler) and `UseStatusCodePages` turn unexpected
  exceptions and unknown routes into `application/problem+json`.
* **Rate limiter** in front of the administrator endpoints (see [pagination and limits](../guides/pagination-and-limits.md)).
* **AdminTokenFilter** on the `/api/admin` route group: one place that checks authentication.
* **Contract-first.** [`reference/openapi.yaml`](../reference/openapi.yaml) is written first; the test
  `ContractTests` fails if a route is added or removed without updating it.

## 3. Request flows

### Download with resume after a network drop

![Resume flow](diagrams/seq-resume.png)

The server keeps no client state: each request is independent and is recorded as its own session. A client
groups them with `X-Transfer-Id`. See [Tutorial 1](../guides/tutorials/01-resumable-download.md).

### Administrator request lifecycle

![Admin request](diagrams/seq-admin.png)

Order of checks for every `/api/admin/*` request: **rate limit → authentication → validation → handler**.
One exception: query parameters and bodies that the framework cannot convert at all (for example `from=yesterday`
or a body that is not JSON) are rejected with `400 validation_failed` while binding, which runs before the token
check; such a request learns nothing but the error.
Each step ends the request with its own Problem Details response, so a client can tell the reasons apart
by `status` and `code`.

### Live monitoring stream

![Live stream](diagrams/seq-live.png)

A slow subscriber never blocks the server: each connection has a bounded queue of 4 snapshots and old
snapshots are dropped. Because every event is a full snapshot, a client that reconnects needs no replay.

## 4. Request–response lifecycle (content request)

1. **Routing** matches `GET /api/files/{name}/content`.
2. **Name check** — `400 invalid_file_name` for `/`, `\`, `..`, a leading dot or an empty name.
3. **Lookup** — `404 file_not_found` if the file is not in the storage folder.
4. **Range check** — a single range starting at or after the end → `416 range_not_satisfiable` with
   `Content-Range: bytes */<length>`; a malformed range is ignored (whole file, `200`).
5. **Session start** (if monitoring is on) — `X-Session-Id` header; the file stream is wrapped in
   `CountingStream`.
6. **Body** — ASP.NET Core range processing writes `200` or `206` with `Content-Range`, `ETag`,
   `Last-Modified`, `Accept-Ranges: bytes`.
7. **Completion** — `Response.OnCompleted` closes the session: `completed`, `interrupted` (client stopped
   reading) or `failed` (5xx).
