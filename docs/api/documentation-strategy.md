# Documentation strategy

This page describes how the API documentation of the project is produced and kept correct. It is written so
that it can be used in the written report.

## Goals and audience

| Reader | Needs | Main entry |
|---|---|---|
| Client developer (Android client, admin web app, scripts) | Exact contract, examples, error handling | Reference, Getting Started, tutorials |
| Administrator / researcher | How to authenticate, monitor, export | Tutorial 2, authentication guide |
| Reviewer | Architecture, design decisions, quality | Architecture overview, this page |

## Approach: contract-first, docs-as-code

1. The **OpenAPI 3.0.3 file** [`reference/openapi.yaml`](reference/openapi.yaml) is written before the code and is
   the single source of truth. The server does not generate its own description; it publishes this file at
   `/openapi.yaml` and renders it with Swagger UI (`/swagger`) and Redoc (`/docs`).
2. Everything else is derived from it or checked against it: JSON Schemas and response samples are generated
   (`tools/generate_api_artifacts.py`); the contract test fails if routes and specification differ.
3. Documentation lives in the same Git repository as the code, in Markdown, and changes in the same commit
   as the code it describes. CI blocks a change that breaks any check.

## Tools

| Purpose | Tool |
|---|---|
| Specification standard | OpenAPI 3.0.3 (chosen over 3.1 for the widest tool support: Swagger UI, Redoc, Prism, code generators) |
| Interactive reference | Swagger UI 5 (try-it-out with the Bearer token) |
| Readable reference | Redoc 2 (server page `/docs` and the static page published with GitHub Pages: https://stellerus.github.io/file-streaming-monitor/api/reference/) |
| Linting | Redocly CLI (`redocly.yaml`, recommended ruleset + rules below; deliberate exceptions with reasons in `.redocly.lint-ignore.yaml`), Spectral (`.spectral.yaml`, `spectral:oas` + custom rules) |
| Example and error-format checks | `tools/check_openapi.py` (examples validated against schemas with `jsonschema`) |
| Contract test | xUnit `ContractTests`: documented operations = implemented routes |
| Mock server / sandbox | Prism (`npx @stoplight/prism-cli mock`), answers with the documented examples |
| Diagrams | Mermaid (sources in Git, rendered to PNG) |
| Runnable examples | `.http` file (VS Code REST Client / JetBrains), Bash scripts, an HTML page |

## Standards followed

* **RFC 9110** HTTP semantics: range requests (`206`, `416`, `Content-Range`, `If-Range`), conditional requests.
* **RFC 9457** Problem Details for every error; extension members `code` and `errors`.
* **RFC 6585** `429 Too Many Requests` with `Retry-After`.
* **RFC 6750** Bearer token usage (`Authorization: Bearer`; query parameter only where headers are impossible).
* **Server-Sent Events** (WHATWG HTML) for the live stream.
* **Semantic Versioning 2.0** for `info.version`; **Keep a Changelog** for the changelog.

## Naming conventions

| Item | Convention | Example |
|---|---|---|
| Paths | lowercase, plural nouns, admin resources under `/api/admin` | `/api/admin/sessions/{id}` |
| Query parameters, JSON properties | camelCase | `bytesSent`, `averageBytesPerSecond` |
| Units in names | explicit suffix | `sizeBytes`, `durationMs`, `bytesPerSecond` |
| `operationId` | verb + noun, camelCase | `listSessions`, `getFileContent` |
| Error codes | snake_case, stable within a major version | `range_not_satisfiable` |
| Custom headers | `X-` + Pascal-Case words | `X-Transfer-Id`, `X-Total-Count` |
| Schema names | PascalCase nouns | `Session`, `MonitoringSnapshot` |
| Example names | camelCase description of the case | `twoFiles`, `reversedPeriod` |
| Documentation files | kebab-case; tutorials numbered | `pagination-and-limits.md`, `01-resumable-download.md` |

## Formatting rules

* Every operation: `summary` (imperative, ≤ 60 characters), `description` when behaviour is not obvious, `tags`,
  at least one example per response with a body and per request body, every parameter with a description and
  an example.
* Every 4xx/5xx response uses the shared `Problem` schema and a named example with the exact server message.
* Guides: task-oriented titles, a “You need” line, numbered steps, a runnable command and the expected output
  for each step, a “What you have learned” summary.
* Tables for parameters, errors and decisions; code blocks always with a language tag.

## Versioning of the documentation

The documentation is versioned together with the API ([versioning](guides/versioning.md)): the specification
version, the changelog entry and the Git tag change in one commit.

## Known gaps and limitations

| Gap | Impact | Plan |
|---|---|---|
| No HTTPS in the server itself | The token is protected only on a trusted network; documented as a security warning | TLS is terminated by a reverse proxy (Caddy) on the public instance, see [deploy/README.md](../../deploy/README.md) |
| Swagger UI and Redoc pages load from a CDN | The interactive pages need internet access | Serve the assets locally if needed |
| SSE stream cannot be fully described by OpenAPI 3.0 | Event format is described in text and examples | Move to OpenAPI 3.2 / AsyncAPI when tool support is mature |
| Prism mock does not validate the token value or stream events | Two scenarios need the real server | Documented in the mock-server guide |
| No consumer-driven contract tests (e.g. Pact) | Client compatibility is checked by the spec-based contract test and client tests only | Add Pact for the Android client if the API grows |
