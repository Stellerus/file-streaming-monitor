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

* A Linux host (1 vCPU and 1 GB RAM are enough for the demo, see [docs/containers.md](../docs/containers.md)) with
  Docker Engine 24+ and the Compose plugin.
* A domain name whose DNS A record points to the host (a free name from a dynamic-DNS service is enough).
* Ports 80 and 443 open in the host firewall.

## Steps

```bash
git clone https://github.com/Stellerus/file-streaming-monitor.git
cd file-streaming-monitor
cp .env.example .env
# In .env set at least:
#   ADMIN_TOKEN=<long random value, e.g. `openssl rand -hex 16`>
#   CLIENT_ID_KEY=<another random value>
#   PUBLIC_DOMAIN=<your domain>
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
| Back up the session journal | `docker compose cp server:/data/db/sessions.db ./sessions-backup.db` |
| Export sessions | web app → Monitoring & export, or `GET /api/admin/export/sessions?format=csv` |

## Security notes

* Keep `.env` only on the host; it is ignored by Git. Rotate `ADMIN_TOKEN` by editing `.env` and running
  `docker compose up -d` again.
* Put only test files into `data/files`: everything in the catalog is public by design (BA 2.8).
* The live stream carries the token in the query string (browser EventSource cannot send headers); nginx and Caddy
  are configured not to write it into their access logs.
