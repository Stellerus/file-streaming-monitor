# Examples

| File | What it is | How to run |
|---|---|---|
| [`api.http`](api.http) | Every endpoint with typical and edge-case requests | VS Code *REST Client* extension or JetBrains HTTP client: open the file, set `@token`, click *Send Request* |
| [`resume-download.sh`](resume-download.sh) | Tutorial 1 as a script: download, interrupt, resume with `Range` + `If-Range`, verify the size | `bash resume-download.sh lecture-01.mp4` |
| [`export-and-stats.sh`](export-and-stats.sh) | Tutorial 2 as a script: statistics for the last hour, paging through sessions, CSV export | `ADMIN_TOKEN=… bash export-and-stats.sh` |
| [`live-dashboard.html`](live-dashboard.html) | Minimal live dashboard on the SSE stream (Tutorial 2, step 2) | Template: serve it from the API's origin (the server sends no CORS headers); the ready-made version is the admin web app on `localhost:3000` |
| [`responses/`](responses) | One JSON file per documented response example, **generated** from the specification | `python tools/generate_api_artifacts.py` |

All scripts default to `http://localhost:8080`; set `BASE_URL` to use another server, or point them at the
mock server ([mock-server.md](../guides/mock-server.md)) to try them without the real server.
