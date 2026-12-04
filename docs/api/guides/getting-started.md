# Getting Started

This guide takes you from a clean machine to your first API calls in about 10 minutes.

## 1. Prerequisites

* **Docker Desktop** (Windows, macOS) or Docker Engine with the Compose plugin (Linux), **or**
* the **.NET 9 SDK** if you want to run the server without Docker.
* `curl` (built into Windows 10+ as `curl.exe`; in PowerShell type `curl.exe`, not `curl`).

## 2. Get the code and set the administrator token

```bash
git clone https://github.com/Stellerus/file-streaming-monitor.git
cd file-streaming-monitor
cp .env.example .env          # Windows PowerShell: Copy-Item .env.example .env
```

Open `.env` and set your own token:

```dotenv
ADMIN_TOKEN=my-long-random-token
```

`.env` is ignored by Git, so the token never reaches the repository. If you leave the value empty, the
server generates a temporary token at start-up and prints it in the log:
`Admin:Token is not set. Temporary administrator token for this run: 3f9c…`.

## 3. Add a file and start the server

Copy any file into `data/files/`, for example a short video `lecture-01.mp4`. Then:

```bash
docker compose up --build
```

Without Docker:

```bash
# Linux/macOS
Admin__Token=my-long-random-token dotnet run --project server/src/FileStreaming.Server
# Windows PowerShell
$env:Admin__Token="my-long-random-token"; dotnet run --project server/src/FileStreaming.Server
```

With Docker the server listens on <http://localhost:8080> and the admin web app on <http://localhost:3000>
(containers: [docs/containers.md](../../containers.md)). `dotnet run` uses the launch profile
`server/src/FileStreaming.Server/Properties/launchSettings.json`: also port 8080, catalog `data/files/` and
journal `data/db/` of the repository.

## 4. First requests

**Is the server up?**

```bash
curl -i http://localhost:8080/health
```

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8

{"status":"ok"}
```

**What files are there?**

```bash
curl http://localhost:8080/api/files
```

```json
[{"name":"lecture-01.mp4","sizeBytes":52428800,"contentType":"video/mp4","modifiedAt":"2026-11-20T09:30:00+00:00"}]
```

**Download the first kilobyte only:**

```bash
curl -i -H "Range: bytes=0-1023" -o part.bin http://localhost:8080/api/files/lecture-01.mp4/content
```

```http
HTTP/1.1 206 Partial Content
Content-Range: bytes 0-1023/52428800
Content-Length: 1024
Accept-Ranges: bytes
ETag: "3200000-8dd0a1b2c3d4e5f"
X-Session-Id: 6f1c2d3e-4b5a-4c7d-8e9f-0a1b2c3d4e5f
```

**See that request as a session (administrator):**

```bash
curl -H "Authorization: Bearer my-long-random-token" http://localhost:8080/api/admin/sessions?limit=1
```

```json
[{"id":"6f1c2d3e-4b5a-4c7d-8e9f-0a1b2c3d4e5f","fileName":"lecture-01.mp4","status":"completed",
  "statusCode":206,"rangeStart":0,"rangeEnd":1023,"bytesExpected":1024,"bytesSent":1024, "...": "..."}]
```

**An error looks like this:**

```bash
curl -i http://localhost:8080/api/admin/stats
```

```http
HTTP/1.1 401 Unauthorized
Content-Type: application/problem+json
WWW-Authenticate: Bearer

{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.2","title":"Unauthorized","status":401,
 "detail":"A valid administrator token is required: send 'Authorization: Bearer <token>'.","code":"unauthorized"}
```

## 5. Explore the full reference

* <http://localhost:8080/swagger> — Swagger UI. Press **Authorize**, paste the token, and use **Try it out**
  on any endpoint.
* <http://localhost:8080/docs> — Redoc, a readable reference with all examples.
* [`reference/openapi.yaml`](../reference/openapi.yaml) — the specification itself; import it into Postman,
  Insomnia or a code generator (`openapi-generator-cli generate -i docs/api/reference/openapi.yaml -g kotlin -o client`).
* [`examples/api.http`](../examples/api.http) — every endpoint, including edge cases, as runnable requests.
* No server at hand? Start the [mock server](mock-server.md) from the same specification.

## 6. Things to know before integrating

* Administrator endpoints are limited to **300 requests per minute** per client IP; use the live stream instead
  of polling ([pagination and limits](pagination-and-limits.md)).
* Session lists are paged with `limit` / `offset`; the total is in `X-Total-Count`.
* Switch on `code` in error responses, not on the text ([errors](errors.md)).
* Keep the token out of URLs except for the event stream ([authentication](authentication.md)).

## 7. Next steps

* [Tutorial 1: resumable download](tutorials/01-resumable-download.md) — integrate a client that survives
  network drops.
* [Tutorial 2: live monitoring and export](tutorials/02-live-monitoring.md) — build a live dashboard and
  export the data for analysis.
* [Architecture overview](../concepts/architecture.md) — how the server handles a request.
