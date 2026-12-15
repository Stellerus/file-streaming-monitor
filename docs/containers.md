# Containers

The whole system starts with one command, as the BA requires for every installation (G4, US-6.1, NFR-15):

```bash
cp .env.example .env              # PowerShell: Copy-Item .env.example .env; then set ADMIN_TOKEN
docker compose up --build -d
docker compose ps                 # both services must be "healthy"
```

| Address | What |
|---|---|
| <http://localhost:3000> | Admin web app (sign in with `ADMIN_TOKEN`) |
| <http://localhost:8080/docs> · <http://localhost:8080/swagger> | API reference (Redoc, Swagger UI) |
| <http://localhost:8080/api/files> | File catalog (files from `data/files/`); the Android client uses this server address |
| <http://localhost:8080/health> | Health check |

The Android client is a mobile app and is not containerised; it connects to the server port.

## Architecture

```mermaid
flowchart LR
    subgraph host["Docker host"]
        subgraph net["Compose network 172.30.0.0/24"]
            admin["admin · 172.30.0.10<br/>nginx + React SPA<br/>:8080"]
            server["server<br/>ASP.NET Core API<br/>:8080"]
            proxy["proxy (profile public) · 172.30.0.11<br/>Caddy, TLS<br/>:80 :443"]
        end
        files[("./data/files<br/>bind mount, read-only")]
        db[("server-db<br/>named volume<br/>SQLite journal")]
    end
    browser["Browser<br/>(administrator)"] -- ":3000" --> admin
    android["Android client"] -- ":8080" --> server
    admin -- "/api/* proxied<br/>(no buffering)" --> server
    proxy -. "public instance" .-> admin
    proxy -. "/docs /swagger /health" .-> server
    server --- files
    server --- db
```

* The web app talks to the API on its own origin: nginx in the `admin` container passes `/api/*` to `server:8080`,
  so no CORS configuration and no API address are built into the app.
* `server` is the only service with state: the catalog files (mounted read-only from the host) and the session
  journal (SQLite in the named volume `server-db`, kept across restarts, rebuilds and `docker compose down`;
  removed only by `docker compose down -v`).
* `proxy` starts only with `--profile public` on the public demo host ([deploy/README.md](../deploy/README.md)).
* The network has a fixed subnet and the two proxies have fixed addresses. The server trusts `X-Forwarded-For`
  only from these two addresses (`TRUSTED_PROXY_NETWORKS`, at most two hops: Caddy → nginx → server). Requests to
  the published ports arrive through the gateway 172.30.0.1, which is not trusted, so a client cannot fake its
  address to escape the rate limit. If 172.30.0.0/24 is already used on a host, change the subnet, the two
  addresses and `TRUSTED_PROXY_NETWORKS` together.

## Files

| File | Purpose |
|---|---|
| [`docker-compose.yml`](../docker-compose.yml) | Services, ports, volumes, health checks, resource limits, restart policy, log rotation |
| [`.env.example`](../.env.example) | Every variable of the Compose file with its default and a comment; copied to `.env` (ignored by Git) |
| [`server/Dockerfile`](../server/Dockerfile) | Server image (used by Compose) |
| [`server/Dockerfile.dockerignore`](../server/Dockerfile.dockerignore) | Build context of the server image: an allow-list (only `server/src`, `Directory.Build.props`, `openapi.yaml`) |
| [`server/Dockerfile.baseline`](../server/Dockerfile.baseline) | The original naive server Dockerfile, kept only to measure the optimisations |
| [`admin/Dockerfile`](../admin/Dockerfile) · [`admin/.dockerignore`](../admin/.dockerignore) | Admin web app image and its build context |
| [`admin/Dockerfile.baseline`](../admin/Dockerfile.baseline) | A naive single-stage admin Dockerfile, kept only to measure the optimisations |
| [`admin/nginx/default.conf.template`](../admin/nginx/default.conf.template) | nginx: SPA routing, asset caching, unbuffered `/api` proxy, `/healthz` |
| [`deploy/Caddyfile`](../deploy/Caddyfile) | HTTPS reverse proxy of the public instance |
| [`tools/measure_containers.sh`](../tools/measure_containers.sh) | Measures build time, image size, rebuild time, cold start and memory |

## Images

### `file-streaming-monitor/server`

| | |
|---|---|
| Purpose | REST API, file delivery with byte ranges, monitoring stream, API documentation pages; writes the session journal |
| Build stage | `mcr.microsoft.com/dotnet/sdk:9.0.321`: compiles and publishes the four projects of `server/src` |
| Runtime base | `mcr.microsoft.com/dotnet/aspnet:9.0.23-noble-chiseled` |
| Why this base | Official Microsoft image with exactly the ASP.NET Core runtime the app targets. "Chiseled" Ubuntu contains only the libraries .NET needs: no shell, no package manager, no ICU (the app uses invariant globalization), runs as the non-root user `app` (UID 1654; the Dockerfile also sets `USER $APP_UID` explicitly). Smaller, fewer CVEs to patch, nothing for an intruder to work with |
| Entry point | `dotnet FileStreaming.Server.dll`, port 8080 |
| Health check | `dotnet FileStreaming.Server.dll --health`: the app checks its own `/health` (the chiseled image has no curl or wget) |
| Size | see [Measurements](#measurements) |

Optimisations, each compared in the measurements with `server/Dockerfile.baseline`:

1. **Multi-stage build.** The SDK (≈ 0.8 GB) exists only in the build stage; the final image gets the published
   output and the runtime.
2. **Restore layer.** Project files are copied and `dotnet restore` runs before the source code is copied, so a code
   change reuses the cached NuGet layer and only compiles.
3. **Minimal build context.** `server/Dockerfile.dockerignore` is an allow-list: the Android project, the web app,
   experiment data and `.git` are never sent to the builder.
4. **Chiseled, non-root runtime** (above). The data folders are created in the build stage and copied with
   `--chown=1654:1654`, so the non-root process can write the database volume.
5. **Framework-dependent publish without an app host** (`-p:UseAppHost=false`): the runtime is already in the base
   layer, which is shared with any other .NET image on the host.

### `file-streaming-monitor/admin`

| | |
|---|---|
| Purpose | Serves the built React SPA and proxies its `/api` calls to the server |
| Build stage | `node:26.15.0-alpine` (Node.js 26 LTS, the same major version as in CI and on the development PC): `npm ci` from the lock file, type check, `vite build` |
| Runtime base | `nginxinc/nginx-unprivileged:1.30.6-alpine` |
| Why this base | The SPA is static files after the build, so a web server is all that is needed at run time. The official unprivileged nginx variant runs as a non-root user (`nginx`, UID 101; `USER 101` in the Dockerfile) on port 8080 and renders configuration templates with `envsubst` at start-up (`API_UPSTREAM`). Alpine keeps it small |
| Health check | `wget -q --spider http://127.0.0.1:8080/healthz` |
| Size | see [Measurements](#measurements) |

Optimisations, compared in the measurements with `admin/Dockerfile.baseline` (single stage: the full Node.js image
with `node_modules` and the sources, served by the Vite preview server as root):

1. **Multi-stage build.** Node.js and `node_modules` are not in the final image, only the built static files.
2. **Dependency layer.** `package*.json` and `npm ci` come before the sources, so a code change reuses the cached
   dependencies.
3. **Minimal build context.** `.dockerignore` excludes `node_modules`, test reports, e2e tests and docs.
4. **A production web server instead of a development tool**, non-root, with a health check; hashed assets are
   cached by browsers for a year, `index.html` is never cached.

### `caddy:2.11.9-alpine` (public instance only)

Official Caddy image, used unchanged with [`deploy/Caddyfile`](../deploy/Caddyfile). Chosen because it obtains and
renews Let's Encrypt certificates by itself (NFR-09: TLS outside the test network) with a short configuration. CI
validates the configuration (`caddy validate`) and starts the `public` profile with `PUBLIC_DOMAIN=localhost`
(certificate from Caddy's local CA) until it is healthy and answers over HTTPS.

## Versions

* **Our images** are tagged with the project version, `IMAGE_TAG` (default `1.0.0`), never `latest`. The version
  follows semantic versioning: a patch for fixes, a minor version for backwards-compatible additions, a major version
  for breaking changes. It is also written into each image as the label `org.opencontainers.image.version`, so a
  running container shows which version it is (`docker inspect`).
* **A release** raises `IMAGE_TAG` in `.env`, builds and starts: `docker compose up -d --build`. The images of
  earlier versions stay on the host under their own tags (or in a registry, if one is used).
* **Rollback:** `IMAGE_TAG=<previous version> docker compose up -d` (without `--build`) starts the previous images
  again. Database migrations only go forward, so before an update that changes the database schema the journal is
  backed up ([deploy/README.md](../deploy/README.md), "Back up the session journal") and restored together with the
  rollback.
* **Base images** are pinned to exact versions in the Dockerfiles (`ARG SDK_VERSION`, `ASPNET_VERSION`,
  `NODE_VERSION`, `NGINX_VERSION`) and in `docker-compose.yml` (Caddy), so a rebuild later uses the same base. Updating
  a base image is a deliberate change of one line, followed by CI and a new project version. A stricter option,
  pinning by digest (`image@sha256:…`), is not used, to keep the files readable; the exact version tags are enough
  for this project.

## Containers

| | `server` | `admin` | `proxy` (profile `public`) |
|---|---|---|---|
| Role | API, file delivery, monitoring, session journal | Web app + same-origin API proxy | HTTPS termination for the public instance |
| Ports (host → container) | `${SERVER_PORT:-8080}` → 8080 (public instance: `127.0.0.1:8080`) | `${ADMIN_PORT:-3000}` → 8080 (public instance: `127.0.0.1:3000`) | 80 → 80, 443 → 443 |
| Address on the network | assigned by Docker | 172.30.0.10 (fixed) | 172.30.0.11 (fixed) |
| Volumes | `./data/files` → `/data/files` (read-only); `server-db` → `/data/db` | — | `./deploy/Caddyfile` (read-only); `caddy-data`, `caddy-config` (certificates) |
| Environment | see [Variables](#environment-variables) | `API_UPSTREAM=server:8080` | `PUBLIC_DOMAIN` |
| Health check | `--health` every 10 s, timeout 3 s, 3 retries, start period 15 s | `/healthz` every 10 s | Caddy admin API (`localhost:2019/config/`) every 10 s |
| Starts after | — | `server` is healthy | `admin` is healthy |
| CPU / memory limit | `${SERVER_CPUS:-2.0}` / `${SERVER_MEMORY:-512M}` (reservation 128M) | `${ADMIN_CPUS:-0.5}` / `${ADMIN_MEMORY:-64M}` | 0.5 / 64M |
| User | `app` (UID 1654), `USER` in the Dockerfile | `nginx` (UID 101), `USER` in the Dockerfile | root inside the container, see below |
| Hardening | non-root, `read_only` root file system + `tmpfs /tmp`, `no-new-privileges` | non-root, `no-new-privileges` | all Linux capabilities dropped except `NET_BIND_SERVICE`, `no-new-privileges` |
| Restart | `unless-stopped` (NFR-08) | `unless-stopped` | `unless-stopped` |
| Stop | `stop_grace_period: 15s`: live streams end at once, transfers still running after 5 s are aborted and saved as interrupted | default (10 s) | default (10 s) |
| Logs | JSON, one event per line (structured logging of the server), rotated 3 × 10 MB | nginx access log, rotated 3 × 10 MB | JSON, rotated |

**Why `proxy` runs as root.** Caddy must bind ports 80 and 443 (below 1024) and write its certificates into its
volumes. Running it as another user would need file capabilities on the binary, which `no-new-privileges` blocks, and
a change of the volume owners. Instead the container keeps root but gets none of root's powers except binding
ports: `cap_drop: ALL`, `cap_add: NET_BIND_SERVICE`. It is used only on the public instance.

On `docker compose stop` or `restart` the server ends the open live streams at once (the dashboards reconnect to
the new instance by themselves) and aborts transfers that are still running after 5 s, so their sessions are saved
as `interrupted` with the bytes sent. After a crash (no clean stop) the container restarts and the server closes
sessions that were left `active` as `interrupted` (NFR-08) and logs how many; their byte counts are those written
at the start, because a crash leaves no time to save them.

## Environment variables

Set in `.env` (template: [`.env.example`](../.env.example)); every variable is optional.

| Variable | Default | Passed to the server as | Meaning |
|---|---|---|---|
| `ADMIN_TOKEN` | empty | `Admin__Token` | Administrator token. Empty: a temporary token is generated and printed in the log (development only); shorter than 16 characters: a warning in the log |
| `ADMIN_TOKEN_SHA256` | empty | `Admin__TokenSha256` | Alternative for production: hex SHA-256 of the token, so the server never holds the token itself; takes precedence when set |
| `CLIENT_ID_KEY` | empty | `Privacy__ClientIdKey` | Key for pseudonyms of client ids in the API, exports, the live stream and logs (HMAC-SHA-256). Empty: random key per start, so pseudonyms change after a restart |
| `TRUSTED_PROXY_NETWORKS` | `172.30.0.10/32,172.30.0.11/32` | `Proxy__KnownNetworks` | Addresses whose `X-Forwarded-For` is trusted: the fixed addresses of `admin` (nginx) and `proxy` (Caddy) |
| `ADMIN_RATE_LIMIT` | `300` | `RateLimit__AdminPermitPerMinute` | Requests per minute and client IP to `/api/admin/*` |
| `MONITORING_ENABLED` | `true` | `Monitoring__Enabled` | Session tracking at start-up; `false` = plain-HTTP baseline of the experiments |
| `RUN_LABEL` | `docker` | `Experiment__RunLabel` | Label stored with every session to tell experiment series apart |
| `LOG_LEVEL` | `Information` | `Logging__LogLevel__Default` | Server log level |
| `SERVER_PORT` / `ADMIN_PORT` | `8080` / `3000` | — | Host ports; may include an address, e.g. `127.0.0.1:8080` on the public instance so that only Caddy (HTTPS) is reachable from outside |
| `SERVER_CPUS` / `SERVER_MEMORY` | `2.0` / `512M` | — | Limits of `server` |
| `ADMIN_CPUS` / `ADMIN_MEMORY` | `0.5` / `64M` | — | Limits of `admin` |
| `IMAGE_TAG` | `1.0.0` | — (build argument `VERSION`) | Version of the built images (tag and label); see [Versions](#versions) |
| `PUBLIC_DOMAIN` | `localhost` | not passed (used by Caddy) | Domain of the public instance |

Set inside the server image (not meant to be changed): `ASPNETCORE_HTTP_PORTS=8080`,
`Storage__Path=/data/files`, `Persistence__SqlitePath=/data/db/sessions.db`.

No secret is stored in the repository or baked into an image: `.env` is ignored by Git and by every build context.

## Minimum host resources

| | CPU | RAM | Disk |
|---|---|---|---|
| Running the system (`server` + `admin`, images built elsewhere or already built) | 1 vCPU | 1 GB | ≈ 0.5 GB for the images + the catalog files |
| Building the images on the same host (`docker compose up --build`) | 2 vCPU | 2 GB | ≈ 3 GB more for the .NET SDK and Node.js build images and caches |
| Recommended for throughput experiments | 2 vCPU | 2 GB | — |

Reasoning: the measured memory of the running containers ([Measurements](#measurements)) is far below the Compose
limits (512 MiB + 64 MiB), and the rest of 1 GB is for the OS and Docker. Building needs more: `dotnet publish`
and `npm ci` + `vite build` run in the large SDK and Node.js images. File delivery streams from disk in 64 KB blocks,
so memory does not grow with file size. For throughput experiments raise or remove `SERVER_CPUS`: a CPU limit caps
the transfer speed.

## Measurements

Produced by [`tools/measure_containers.sh`](../tools/measure_containers.sh), which runs in GitHub Actions (job
`containers`, a clean Linux runner without a warm cache; results in the job summary and the artifact
`container-measurements`) and can be run locally (`bash tools/measure_containers.sh`).

What is measured: build without cache; rebuild with cache after a one-line change in the server code; image size;
cold start = `docker run` until the first successful health response; memory when idle and the peak under 20
parallel downloads of a 50 MB file.

<!-- MEASUREMENTS:START -->
CI run of 15 Dec 2026 with the pinned base images (.NET 9.0.23, nginx 1.30.6, Node.js 26.15.0), GitHub-hosted runner
(Linux x86_64, Docker 29.4.2), no build cache. "Before" are `server/Dockerfile.baseline` and
`admin/Dockerfile.baseline` (single stage, full base image), "after" the images of `docker-compose.yml`. Size as
reported by `docker image inspect` (`.Size`).

| Metric | Server, before | Server, after | Change | Admin, before | Admin, after | Change |
|---|---|---|---|---|---|---|
| Build without cache, s | 25.3 | 12.9 | −49 % | 34.6 | 12.8 | −63 % |
| Rebuild after a one-line code change, s | 14.6 | 7.5 | −49 % | — | — | — |
| Image size, MiB | 106.9 | 53.3 | −50 % | 504.9 | 24.7 | −95 % |
| Cold start to the first healthy response, s | 1.6 | 1.3 | — | 0.5 | 1.7 | — |
| Memory when idle, MiB | 47.5 | 47.5 | — | 97.0 | 7.1 | −93 % |
| Peak memory, 20 parallel downloads of 50 MB (all 20 succeeded), MiB | 80.5 | 83.1 | — | — | — | — |

* **Size and build time** come from the multi-stage builds, the chiseled .NET runtime (no shell, no package
  manager, no ICU) and nginx instead of Node.js for the web app, and from the dependency layers: after a code change
  the NuGet restore is taken from the cache, so only the compilation runs again. Absolute build times vary between
  runs on shared CI runners by a few seconds; the ratio stays about one half.
* **Cold start** of the server is dominated by the .NET start-up and the database migration, not by the image, so
  it barely changes. The web app container needs 1.7 s because the entrypoint of the nginx image runs its
  configuration scripts (rendering the template with `envsubst`, IPv6 and worker settings) before nginx starts;
  the baseline's Vite preview server answers after 0.5 s. Both are far below the health check's start period, and
  the web app starts only after the server is healthy anyway.
* **Memory** of the server does not depend on the image and does not grow with the file size (files are streamed
  in 64 KB blocks): 20 parallel 50 MB downloads add about 35 MiB. The web app needs 7 MiB instead of 97 MiB.
* An earlier run of 4 Dec 2026 with nginx 1.27 (before the base images were pinned) gave the same picture: server
  image 53.3 MiB (−50 %), web app image 20.3 MiB (−96 %).
<!-- MEASUREMENTS:END -->

## Docker Desktop and transfer metrics

On Windows and macOS, Docker Desktop forwards published ports through its own user-space proxy. During testing a
throttled 500 KB/s download showed it reading ahead about 20 MB from the server: the server-side counters ran ahead
of what the client had received and the speed chart became bursty. The same download with `dotnet run` (no
container) was smooth and stayed within ≈ 1 MB of the client.

What the project does about it:

* nginx in `admin` is configured with `proxy_buffering off`, `proxy_request_buffering off` and
  `proxy_max_temp_file_size 0`, and Caddy with `flush_interval -1`, so our own proxies add no read-ahead.
* Every session stores a `run_label` (`RUN_LABEL`), so measurements taken with Docker Desktop, natively and on a
  Linux host are never mixed in one series.
* Throughput experiments of the diploma are run natively or on a Linux host, where Docker publishes ports through
  the kernel (iptables) without a user-space proxy. Docker Desktop is used for functional checks.

## How to verify

| Claim | Check |
|---|---|
| One command starts the system | `docker compose up --build -d` then `docker compose ps`: `server` and `admin` are `healthy` |
| Health checks | `docker inspect --format '{{.State.Health.Status}}' file-streaming-monitor-server-1` |
| Non-root | `docker compose exec admin id` (uid 101); server: `docker inspect -f '{{.Config.User}}' file-streaming-monitor/server:1.0.0` → `1654` (user `app`) |
| Image versions | `docker image ls --filter "reference=file-streaming-monitor/*"` (tag `1.0.0`); `docker inspect -f '{{index .Config.Labels "org.opencontainers.image.version"}}' file-streaming-monitor/server:1.0.0` → `1.0.0` |
| Public profile | `docker compose --profile public up -d --wait` with `PUBLIC_DOMAIN=localhost`, then `curl -k https://localhost/health`; also a CI step |
| Read-only root file system | `docker inspect -f '{{.HostConfig.ReadonlyRootfs}}' file-streaming-monitor-server-1` → `true` |
| Limits | `docker stats --no-stream` (MEM LIMIT column) |
| Journal survives a restart | download a file, `docker compose restart server`, the session is still in the web app |
| Image sizes | `docker image inspect -f "{{.Size}}" file-streaming-monitor/admin:1.0.0` (the measured value, in bytes); `docker image ls` shows the disk usage, which with the containerd image store of Docker Desktop is several times larger |
| Measurements | GitHub Actions → workflow CI → job `containers` → summary |

## Not done, and why

These suggestions are deliberately not implemented; the reasons are recorded so that the decision can be revisited.

* **Separate frontend and backend networks.** The Android client talks to the server directly on port 8080, and a
  Docker network marked `internal` cannot publish ports, so the server would stay on a network reachable from the
  host in any case. The protection that a split would give is already in place by other means: on the public
  instance only Caddy's ports 80 and 443 are reachable from outside (the server and web app ports are bound to
  `127.0.0.1`), and the server trusts `X-Forwarded-For` only from the two proxy addresses. A split would also have to
  rebuild the fixed-address scheme of the proxies, which the rate limit depends on.
* **A vulnerability scanner in CI** (Trivy, Grype). The base images are kept current instead: they are pinned to
  versions that are supported and patched at the time of the release (.NET 9.0.23, nginx 1.30.6 stable, Caddy 2.11.9,
  Node.js 26.15.0 LTS), the final server image is chiseled (no shell, no package manager) and the Node.js image is used
  only in the build stage, so it is not part of any running container. A scanner was left out because it adds a
  third-party tool with its own supply-chain risk (the Trivy images and GitHub Action were compromised in March
  2026) and would need a policy for findings without a fix; it is the first addition for a long-running deployment.
* **A Prometheus endpoint (`/metrics`).** The BA lists Prometheus only as an optional extension (section 2.4). The
  system already exposes its metrics in its own form: the live stream, `GET /api/admin/monitoring/snapshot`,
  statistics and export ([realtime.md](realtime.md)). A second format would add a dependency without a user of it in
  this project.
* **Separate Compose files for development and production.** One file with profiles covers both cases: development
  uses the defaults, the public instance adds the `public` profile and a few values in `.env` (domain, ports bound to
  the host, token). Separate files would duplicate most of the configuration and could drift apart.

