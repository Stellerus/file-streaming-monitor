# File Streaming Monitor API — documentation

REST API of the File Streaming Monitor server: file catalog, file delivery with HTTP byte ranges (pause,
resume, video seeking), per-transfer session metrics, live monitoring and export of experiment data.
**Current version: 1.2.0** ([changelog](CHANGELOG.md)).

## Contents

| Section | Document | For whom |
|---|---|---|
| **Start here** | [Getting Started](guides/getting-started.md) — run the server, first requests, token | everyone |
| **Reference** | [Online reference (Redoc, GitHub Pages)](https://stellerus.github.io/file-streaming-monitor/api/reference/) · [OpenAPI 3.0.3 specification](reference/openapi.yaml) · with the server running: [Swagger UI](http://localhost:8080/swagger) · [Redoc](http://localhost:8080/docs) | client developers |
| **Concepts** | [Architecture overview](concepts/architecture.md) — system context, modules, request flows, lifecycle | everyone |
| **Guides** | [Authentication and security](guides/authentication.md) | everyone |
| | [Errors: format, taxonomy, recovery](guides/errors.md) | client developers |
| | [Pagination, rate limits, idempotency](guides/pagination-and-limits.md) | client developers |
| | [Versioning](guides/versioning.md) · [Changelog](CHANGELOG.md) | client developers |
| | [Mock server (sandbox)](guides/mock-server.md) | client developers |
| **Tutorials** | [1. A download that survives network drops](guides/tutorials/01-resumable-download.md) | mobile / client developers |
| | [2. Live monitoring, statistics and export](guides/tutorials/02-live-monitoring.md) | administrators, researchers |
| **Examples** | [Runnable requests and scripts](examples/README.md) · [response samples](examples/responses) | everyone |
| **Schemas** | [JSON Schemas of the data models](schemas) (generated from the specification) | client developers |
| **About these docs** | [Documentation strategy](documentation-strategy.md) | reviewers |

## The API at a glance

| Group | Endpoints | Auth |
|---|---|---|
| Health | `GET /health` | — |
| Files | `GET /api/files` · `GET /api/files/{name}` · `GET /api/files/{name}/content` (Range) | — |
| Sessions | `GET /api/admin/sessions` (paged) · `GET /api/admin/sessions/{id}` | Bearer |
| Statistics | `GET /api/admin/stats` | Bearer |
| Monitoring | `GET`/`PUT /api/admin/monitoring` · `GET /api/admin/monitoring/snapshot` · `GET /api/admin/monitoring/stream` (SSE) | Bearer (stream: also `access_token`) |
| Export | `GET /api/admin/export/sessions?format=csv\|json` | Bearer |

## Conventions

* **Base URL** `http://localhost:8080` (local Docker Compose stack).
* **JSON** UTF-8, camelCase property names, `null` written explicitly; unknown fields must be ignored by clients.
* **Time** ISO 8601 with offset, UTC. **Units** bytes, bytes per second, milliseconds.
* **Errors** always `application/problem+json` with a stable `code` ([errors](guides/errors.md)).
* **Client headers** `X-Client-Id` (installation) and `X-Transfer-Id` (one logical download) are optional and
  stored with the session. Responses show the client id only as a pseudonym (`c_` + 12 hex characters).

## Folder structure

```text
docs/api/
├── README.md                 this page (table of contents)
├── CHANGELOG.md              API changes per version
├── documentation-strategy.md tools, standards, conventions, known gaps
├── reference/                openapi.yaml (source of truth) + index.html (Redoc)
├── concepts/                 architecture overview + diagrams (Mermaid sources and PNG)
├── guides/                   getting started, authentication, errors, pagination, versioning, mock server
│   └── tutorials/            step-by-step integration tutorials
├── examples/                 api.http, scripts, live dashboard, responses/ (generated)
└── schemas/                  JSON Schema per data model (generated)
```

## Quality checks

| Check | Tool | Where |
|---|---|---|
| Specification is valid OpenAPI and follows the ruleset | Redocly CLI (`redocly.yaml`), Spectral (`.spectral.yaml`) | CI |
| Every operation has summary, tags, examples for each response and request body; every 4xx is Problem Details; every JSON example matches its schema | `tools/check_openapi.py` | CI |
| Generated examples and schemas are up to date | `tools/generate_api_artifacts.py --check` | CI |
| Every server route is documented and every documented operation exists | `ContractTests` (xUnit) | CI |
| The behaviour shown in the examples (ranges, 401, 404, 416, 429, validation, pagination, export, SSE) | `RangeDeliveryTests`, `AdminApiTests`, `RateLimitTests` | CI |
