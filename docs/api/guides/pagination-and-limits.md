# Pagination, rate limits and idempotency

## Pagination

`GET /api/admin/sessions` uses **offset pagination**, newest session first:

| Parameter | Default | Range | Meaning |
|---|---|---|---|
| `limit` | 100 | 1–1000 | Page size |
| `offset` | 0 | ≥ 0 | Sessions to skip |
| `status` | — | `active`, `completed`, `interrupted`, `failed` | Filter before paging |

The response header **`X-Total-Count`** is the number of sessions that match the filter. Pages:
`offset = (page − 1) × limit`, page count = `ceil(X-Total-Count / limit)`.

```bash
curl -i -H "Authorization: Bearer $TOKEN" "http://localhost:8080/api/admin/sessions?limit=20&offset=40&status=failed"
```

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
X-Total-Count: 137
```

**Why offset and not cursor pagination.** Sessions are kept in memory, the data set of one experiment is
small (hundreds to a few thousand), and administrators jump to arbitrary pages. The known weakness — new
sessions shift the pages while you read them — is acceptable for monitoring; for a stable full data set use
the export (`/api/admin/export/sessions`), which returns every session in one response.

Other lists (`GET /api/files`) are not paged: a storage folder of a test server has tens of files.

## Rate limits

| Scope | Limit | Window | Key |
|---|---|---|---|
| `/api/admin/*` | 300 requests (configurable: `RateLimit__AdminPermitPerMinute`) | fixed, 1 minute | client IP address |
| `/health`, `/api/files*` | none | — | — |

File delivery is deliberately not limited: a limit would distort the throughput experiments. The live stream
counts as one request per connection.

When the limit is used up:

```http
HTTP/1.1 429 Too Many Requests
Retry-After: 42
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc6585#section-4","title":"Too many requests","status":429,
 "detail":"The administrator API allows a limited number of requests per minute. Retry after 42 s.","code":"rate_limited"}
```

Clients should wait `Retry-After` seconds; polling dashboards should prefer the live stream to polling.

## Idempotency

| Operation | Safe | Idempotent | Notes |
|---|---|---|---|
| All `GET` | yes | yes | Content requests create a session record as a side effect (monitoring), but repeating them does not change the file or the result |
| `PUT /api/admin/monitoring` | no | **yes** | Sets the switch to the given value; sending `{"enabled": false}` twice has the same result as once |

The API has no `POST` or `DELETE` operations, so no idempotency keys are needed. Any request may be retried
after a timeout without side effects beyond an extra session record.

## Conditional requests

Content responses carry `ETag` and `Last-Modified`. Send `If-Range: <ETag>` together with `Range` when resuming:
if the file changed, the server answers `200` with the new file instead of a range of the old one.
