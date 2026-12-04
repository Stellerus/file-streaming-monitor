# Public demo instance

The public instance is deployed exactly as the BA prescribes for every installation: one `docker compose up` on a
Linux host (G4, US-6.1, NFR-15). The only addition is the `public` profile, which puts
[Caddy](https://caddyserver.com/) in front of the system for HTTPS with automatic certificates (NFR-09: TLS outside
the test network).

```text
Internet ──HTTPS──▶ proxy (Caddy, :80/:443)
                     ├─ /docs, /swagger, /openapi.yaml, /health ──▶ server:8080
                     └─ everything else (web app, /api, downloads, live stream) ──▶ admin:8080 (nginx) ──▶ server:8080
```

## Requirements

* A Linux host with Docker Engine 24+ and the Compose plugin: 2 vCPU and 2 GB RAM to build the images on the host
  (1 vCPU and 1 GB are enough to run them), see [docs/containers.md](../docs/containers.md#minimum-host-resources).
* A domain name whose DNS A record points to the host (a free name from a dynamic-DNS service is enough).
* Only ports 80 and 443 reachable from outside. Docker publishes ports past host firewalls such as ufw, so the plain
  HTTP ports of the server and the web app are bound to 127.0.0.1 in `.env` (below) instead of relying on a firewall.

## Steps

```bash
git clone https://github.com/Stellerus/file-streaming-monitor.git
cd file-streaming-monitor
cp .env.example .env
# In .env set at least:
#   ADMIN_TOKEN=<long random value, e.g. `openssl rand -hex 16`>   (or ADMIN_TOKEN_SHA256=<its SHA-256>)
#   CLIENT_ID_KEY=<another random value>
#   PUBLIC_DOMAIN=<your domain>
#   SERVER_PORT=127.0.0.1:8080        # reachable only from the host itself; the outside goes through Caddy
#   ADMIN_PORT=127.0.0.1:3000
mkdir -p data/files            # put the test files of the catalog here
docker compose --profile public up -d --build
docker compose ps              # server and admin must be "healthy"
```

Open `https://<your domain>` (web app), `https://<your domain>/docs` (API reference). The Android client uses
`https://<your domain>` as the server address.

## Operation

| Task | Command |
|---|---|
| Logs (JSON, one event per line) | `docker compose logs -f server` |
| Update to the latest version | `git pull && docker compose --profile public up -d --build` |
| Stop | `docker compose --profile public down` (the session journal stays in the `server-db` volume) |
| Back up the session journal | `docker compose stop server && docker compose cp server:/data/db ./db-backup && docker compose start server` — the journal uses SQLite write-ahead logging, so recent rows can still be in `sessions.db-wal`; a clean stop writes them into `sessions.db`, and the whole folder is copied |
| Export sessions | web app → Monitoring & export, or `GET /api/admin/export/sessions?format=csv` |

## Security notes

* Keep `.env` only on the host; it is ignored by Git. Rotate `ADMIN_TOKEN` by editing `.env` and running
  `docker compose up -d` again.
* Put only test files into `data/files`: everything in the catalog is public by design (BA 2.8).
* The live stream carries the token in the query string (browser EventSource cannot send headers); only the stream
  accepts it there, and nginx and Caddy are configured not to write it into their access logs. Access logs contain
  client IP addresses (BA 2.8: diagnostics, 30 days).
* The client address for the admin rate limit is taken from `X-Forwarded-For` only as set by Caddy and nginx
  (fixed addresses on the Compose network), so it is the real client's address and cannot be faked.
* Known limitation of a long-running public instance: file delivery is not rate limited (it is the product), and
  every request — also a refused one — is a row in the journal; there is no automatic retention yet. Export and
  reset the journal (`docker compose down -v` removes it) between experiment series.
