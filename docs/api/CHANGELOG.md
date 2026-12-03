# API changelog

All notable changes to the File Streaming Monitor API. Format: [Keep a Changelog](https://keepachangelog.com/);
versions: [semantic versioning](guides/versioning.md).

## [Unreleased]

### Fixed
- `GET /api/files/{name}/content`: a `Range` header with a unit other than `bytes` (for example `items=0-10`) is now ignored and the whole file is returned with `200`, as RFC 9110 requires; before, it was answered with `206`.

### Changed
- Sessions are kept in a database (SQLite) and survive a restart of the server. Sessions that were `active` when the server stopped are listed as `interrupted` after the next start.
- `totalBytesPerSecond` (stats without a period, live snapshots) is measured from everything the server sent during the last second, so short transfers that ended within that second are counted too.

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
