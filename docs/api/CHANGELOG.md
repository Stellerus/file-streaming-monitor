# API changelog

All notable changes to the File Streaming Monitor API. Format: [Keep a Changelog](https://keepachangelog.com/);
versions: [semantic versioning](guides/versioning.md).

## [1.2.0] – 2026-12-04

### Added
- Live stream: `windows` in every snapshot with sliding-window aggregates of the last 5 s and the last 60 s (bytes, average and peak throughput, 95th percentile of session speeds, peak concurrency, started/completed/interrupted/failed sessions, error rate). New schema `MonitoringWindow`.
- Live stream: `retry: 2000` at the start of the stream and an `id` (increasing snapshot number) on every event.
- Live stream: a snapshot is also sent at once when a transfer starts or ends (at most one extra snapshot per 200 ms), so the dashboard no longer waits for the next one-second sample. New field `sampledAt` in `MonitoringSnapshot`: the end of the sample the speeds and windows come from.
- `GET /api/admin/monitoring/snapshot`: the current live snapshot as plain JSON, without opening the stream.

### Changed
- `clientId` in sessions, exports and the live stream is now the pseudonym of the id the client sent (`c_` + 12 hexadecimal characters, HMAC-SHA-256 with the server's key `CLIENT_ID_KEY`). The id itself is kept only in the server's session journal (BA 2.8, data minimisation). Clients that only display or group by `clientId` need no changes.
- Sessions are kept in a database (SQLite) and survive a restart of the server. Sessions that were `active` when the server stopped are listed as `interrupted` after the next start.
- The token in the query string (`access_token`) is accepted only by the live stream, as documented; other administrator endpoints need the `Authorization` header.
- A conditional request answered with `304 Not Modified` is recorded as a completed session with nothing expected (it was recorded as interrupted).
- `totalBytesPerSecond` (stats without a period, live snapshots) is measured from everything the server sent during the last second, so short transfers that ended within that second are counted too.

### Fixed
- `GET /api/files/{name}/content`: a `Range` header with a unit other than `bytes` (for example `items=0-10`) is now ignored and the whole file is returned with `200`, as RFC 9110 requires; before, it was answered with `206`.

### Documentation
- Descriptions for `getFile`, `getSession` and `getMonitoring`; example of an active session for `getSession`.

## [1.1.0] – 2026-11-24

### Added
- `offset` query parameter and `X-Total-Count` response header on `GET /api/admin/sessions` (offset pagination).
- Rate limit on `/api/admin/*`: 300 requests per minute per client IP; `429` with `Retry-After` and error code `rate_limited`.
- Documentation: architecture overview, authentication, errors, pagination and limits, versioning, runnable examples, JSON Schemas.

## [1.0.0] – 2026-11-24

### Added
- Transfer sessions recorded for every content request (`X-Session-Id`, optional `X-Client-Id`, `X-Transfer-Id`).
- `GET /api/admin/sessions`, `GET /api/admin/sessions/{id}`, `GET /api/admin/stats`.
- `GET`/`PUT /api/admin/monitoring` (switch for the plain-HTTP baseline E-0) and `GET /api/admin/monitoring/stream` (Server-Sent Events, one snapshot per second).
- `GET /api/admin/export/sessions?format=csv|json`.
- Administrator token (`Authorization: Bearer`, `access_token` for EventSource).
- `GET /api/files/{name}` (file details).
- Problem Details with a stable `code` for every error; `416` answered with Problem Details and `Content-Range: bytes */length`.

## [0.1.0] – 2026-11-17

### Added
- `GET /health`, `GET /api/files`.
- `GET /api/files/{name}/content` with single byte ranges (`206`, `416`), `ETag`, `If-Range`; path traversal protection.
