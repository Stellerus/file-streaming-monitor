# Errors

## Error format

Every error response is `application/problem+json` (RFC 9457):

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "File not found",
  "status": 404,
  "detail": "There is no file named 'lecture-99.mp4' in the catalog.",
  "code": "file_not_found",
  "traceId": "00-6a1f2b3c4d5e6f708192a3b4c5d6e7f8-1a2b3c4d5e6f7081-00"
}
```

| Field | Always present | Use it for |
|---|---|---|
| `status` | yes | Same as the HTTP status |
| `title` | yes | Short summary for logs |
| `type` | yes | Link to the HTTP status definition |
| `code` | for API errors | **Program logic** — switch on it; it never changes within a major version |
| `detail` | usually | Text that can be shown to a person |
| `errors` | `validation_failed` only | Messages per field: `{"limit": ["limit must be between 1 and 1000."]}` |
| `traceId` | yes | Quote it when reporting a problem; it is in the server log |

Clients must not parse `title` or `detail` — they may be reworded. A `404` for an unknown URL has no `code`.

## Error taxonomy

| Class | `code` | HTTP | Retry? | Recovery |
|---|---|---|---|---|
| **Client input** | `invalid_file_name` | 400 | no | Use a name exactly as returned by `GET /api/files` (URL-encode spaces) |
| | `validation_failed` | 400 | no | Fix the field named in `errors` |
| **Not found** | `file_not_found` | 404 | no | Refresh the catalog; the file was removed or renamed |
| | `session_not_found` | 404 | no | The id is not in the journal (wrong id or the database was reset); list the sessions again |
| **Range** | `range_not_satisfiable` | 416 | no | If the local copy has `total` bytes (`Content-Range: bytes */total`), it is complete; otherwise restart from byte 0 |
| **Authentication** | `unauthorized` | 401 | after fixing | Send a valid token ([authentication](authentication.md)) |
| **Load** | `rate_limited` | 429 | yes, after `Retry-After` | Wait, then retry |
| **Server** | `server_error` | 500 | yes, with backoff | Retry after 1, 2, 4 … s; report the `traceId` if it persists |
| **Network** (no HTTP response) | — | — | yes, with backoff | Resume downloads with `Range` (see [Tutorial 1](tutorials/01-resumable-download.md)) |

## Errors that are not errors

* **Malformed or multiple ranges** (`Range: bytes=abc`, `bytes=0-1,5-9`) → `200` with the whole file (RFC 9110).
* **Interrupted sessions** — a pause, a cancel and a network drop all look the same to the server; the session
  becomes `interrupted` and is **not** counted in `errorRate`.

## Errors recorded in statistics

Failed content requests are stored as sessions with `status: failed` and an `errorCode`
(`invalid_file_name`, `file_not_found`, `range_not_satisfiable`, `server_error`) and are counted in
`GET /api/admin/stats` → `errorsByType`. This is how an administrator sees, for example, clients asking for a
removed file.
