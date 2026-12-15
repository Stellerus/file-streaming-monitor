# Real-time analytics

The system watches file transfers while they happen. Every byte the server sends and every start and end of a
transfer is an event; the server aggregates the events as they arrive and pushes a snapshot to the administrator's
dashboard once per second. Requirements from the BA: **K3 / NFR-06**, server event to screen: median ≤ 1 s, p95
reported, refresh interval ≤ 1 s; **US-4.1**: the dashboard shows a started or ended session within 1 s;
**NFR-04**: metrics collection costs at most 5 % of throughput; **NFR-05**: 20 simultaneous sessions.

## Events

| Event | Source and trigger | Frequency | Carried data |
|---|---|---|---|
| **Bytes sent** | A real download: an Android client, a browser or curl requests `GET /api/files/{name}/content` (whole file or a byte range); every block read from the file and handed to the response | One per block of up to 64 KB (≈ 1 600 per second at 100 MB/s) | Session, number of bytes |
| **Session started** | The same request, after the name, the file and the range are checked | One per request | File, client pseudonym, transfer id, expected bytes, time |
| **Session ended** | End of the HTTP response: completed (also `304 Not Modified`), interrupted (the client went away or stopped reading) or failed (5xx, 416) | One per request | Status, HTTP code, error code, bytes, duration |
| **Request refused** | A request refused before any data (400 invalid name, 404 unknown file) | One per request | Recorded directly as a failed session; counted in `failed`, not in `sessionsStarted` |

The events come only from real transfers; there is no simulated or pre-recorded data. Without downloads the
stream still sends a snapshot every second, with zero speed and no transfers.

## Event path

```mermaid
flowchart LR
    subgraph Client["Source"]
        A["Android app / browser / curl<br/>GET /api/files/{name}/content"]
    end
    subgraph Server["Server (one process)"]
        direction LR
        subgraph Ingestion
            E["FileEndpoints<br/>+ CountingStream"] --> T["TransferTracker"]
            T --> C["TransferCounters<br/>(atomic counters)"]
            T --> R["Active sessions<br/>(in memory)"]
            T --> J[("Session journal<br/>SQLite")]
        end
        subgraph Processing["Processing (every 1 s)"]
            M["MetricsTicker"] --> P["MonitoringPipeline"]
            P --> S["ThroughputSampler<br/>→ MetricsSample"]
            S --> W["SlidingWindowAggregator<br/>5 s · 60 s"]
            S --> B["SnapshotBuilder<br/>(pseudonymises client ids)"]
            W --> B
        end
        subgraph Serving
            B --> F["LiveFeed<br/>queue of 4 per subscriber"]
            F --> H["GET /api/admin/monitoring/stream<br/>(SSE)"]
        end
        C --> S
        R --> S
    end
    subgraph Browser["Admin web app"]
        N["nginx (no buffering)"] --> ES["EventSource<br/>useLiveMonitoring"]
        ES --> ST["Jotai state<br/>snapshot + 60-point history"]
        ST --> UI["Dashboard: tiles, speed chart,<br/>transfers, sliding windows"]
    end
    A -- "bytes, start, end" --> E
    H -- "text/event-stream" --> N
```

| Step | What happens | Where |
|---|---|---|
| 1. Source | A client downloads a file; each written block is counted by a stream wrapper | [`FileEndpoints.cs`](../server/src/FileStreaming.Server/FileEndpoints.cs), [`CountingStream.cs`](../server/src/FileStreaming.Server/Http/CountingStream.cs) |
| 2. Ingestion | `TransferTracker` adds the bytes to the session and to the global counter (two atomic adds per block, no lock, no database access); start and end update the counters, the active-session registry and the journal, and ask for an immediate snapshot (`ILiveUpdateTrigger`) | [`TransferTracker.cs`](../server/src/FileStreaming.Application/Sessions/TransferTracker.cs), [`TransferCounters.cs`](../server/src/FileStreaming.Application/Monitoring/TransferCounters.cs) |
| 3. Processing | Once per second the sampler takes the difference of the counters → one `MetricsSample` (bytes, started, completed, interrupted, failed, speed of each active session); observers receive it, and the sliding-window aggregator keeps the last 60 s | [`ThroughputSampler.cs`](../server/src/FileStreaming.Application/Monitoring/ThroughputSampler.cs), [`SlidingWindowAggregator.cs`](../server/src/FileStreaming.Application/Monitoring/SlidingWindowAggregator.cs) |
| 4. Snapshot | Every second, and at once when a transfer starts or ends (at most one extra snapshot per 200 ms), the builder combines the active sessions as they are now with the speeds and windows of the latest sample; client ids become pseudonyms; the JSON is serialised **once** for all subscribers and numbered | [`LiveSnapshots.cs`](../server/src/FileStreaming.Application/Monitoring/LiveSnapshots.cs) |
| 5. Delivery | `LiveFeed` puts the frame into a bounded queue of every subscriber; the SSE endpoint writes it and flushes | [`LiveFeed.cs`](../server/src/FileStreaming.Infrastructure/Live/LiveFeed.cs), [`AdminEndpoints.cs`](../server/src/FileStreaming.Server/AdminEndpoints.cs) |
| 6. Proxy | nginx of the web app passes the stream through without buffering | [`default.conf.template`](../admin/nginx/default.conf.template) |
| 7. Client | `EventSource` receives the event; the hook stores the snapshot and the speed history (one point per sample) in global state | [`useLiveMonitoring.ts`](../admin/src/features/live/useLiveMonitoring.ts), [`live.ts`](../admin/src/shared/state/live.ts) |
| 8. Screen | The dashboard re-renders the tiles, the chart, the transfer table and the windows table, without a page reload | [`DashboardPage.tsx`](../admin/src/pages/dashboard/DashboardPage.tsx) |

The whole real-time module is in one place: [`server/src/FileStreaming.Application/Monitoring`](../server/src/FileStreaming.Application/Monitoring)
(counters, sampler, windows, snapshot builder, pipeline). It depends only on interfaces; the HTTP layer only hosts
the one-second timer ([`MetricsTicker.cs`](../server/src/FileStreaming.Server/Hosting/MetricsTicker.cs)), the SSE
endpoint and the snapshot endpoint. Unit tests: [`MonitoringTests.cs`](../server/tests/FileStreaming.UnitTests/Application/MonitoringTests.cs).

## Architecture: ingestion, processing, storage, serving

| Layer | Components | Data kept |
|---|---|---|
| Ingestion | `CountingStream` → `TransferTracker` → `TransferCounters`, active-session registry | Monotonic counters since start; byte counter of every active session |
| Processing | `ThroughputSampler`, `SlidingWindowAggregator` (and any further `IMetricsSampleObserver`) | One sample per second; the last 60 samples |
| Storage | In memory: live state (above). SQLite: every session, written at its start and its end | Live: about 60 samples + active sessions. History: all sessions |
| Serving | `SnapshotBuilder`, `MonitoringPipeline`, `LiveFeed`, SSE endpoint; REST for current state and history | Latest frame (sent first to a new subscriber); queue of 4 frames per subscriber |

## What is real-time and how fast

| Data | Origin | On screen | Target delay |
|---|---|---|---|
| A transfer started or ended | Stream (extra snapshot at once) | Dashboard: transfers table, "Active transfers" | Milliseconds; ≤ 1 s required (K3) |
| Active transfers: file, client pseudonym, bytes, progress, current speed | Stream | Dashboard: transfers table | ≤ 1 s (median), K3 |
| Total speed of the server | Stream | Tile and one-minute chart (60 points) | ≤ 1 s |
| Sliding windows, last 5 s and last 60 s: average and peak speed, p95 of session speeds, peak concurrency, sessions started/completed/interrupted/failed, error rate | Stream | Tiles "Error rate, last minute", "Active transfers" hint, windows table | ≤ 1 s |
| Totals of the whole journal (all sessions, error rate since the start of the series) | `GET /api/admin/stats` | Tile "Sessions in the journal", every 10 s | Not real-time by design: history from the database |
| Session list and details | `GET /api/admin/sessions` | Sessions page: reloaded when the stream reports that a session started or ended, and every 5 s while transfers are active; a details page of an active session every 2 s | Triggered by stream events; the rows themselves come from the database |

**Why the target is 1 s.** The BA sets it (K3, NFR-06, US-4.1): an administrator watches the load and needs to see
a stalled or failed transfer "now", and one second is below the limit at which a person perceives the display as
lagging behind events they cause themselves (e.g. starting a download on the phone next to the screen). Shorter
intervals would not add information for a person but would multiply traffic to every open dashboard.

**Which events are pushed at once and which are aggregated.** A started or ended transfer is pushed at once: the
tracker asks the pipeline for an extra snapshot, so the dashboard shows the change within milliseconds. Bytes are
different: a single transfer at 100 MB/s produces about 1 600 block events per second; pushing each of them to
every browser would cost far more than the transfer itself (NFR-04: ≤ 5 % overhead) and nobody can read them. Block
events are therefore *ingested* continuously and exactly (atomic counters, so even a session that starts and ends
between two samples is counted), *aggregated* in a one-second tumbling window, and *delivered* with every snapshot.
Speeds need an interval anyway: a speed is bytes per time. Bursts of short range requests (seeking in a video) are
limited to one extra snapshot per 200 ms; a change inside that gap appears with the next snapshot.

**Delay budget (event → screen).** Session started or ended: building and serialising the snapshot (well under
1 ms) → queue and network (measured below) → React render (one frame, ≈ 16 ms). Speed and windows: plus the wait for
the next sample, 0–1 s. Both stay below the 1 s of K3.

## Transfer format

`GET /api/admin/monitoring/stream`, `Content-Type: text/event-stream`
([OpenAPI](api/reference/openapi.yaml), operation `streamMonitoring`):

```text
retry: 2000

id: 4211
event: snapshot
data: {"generatedAt":"2026-11-24T12:00:01+00:00","sampledAt":"2026-11-24T12:00:01+00:00","activeSessions":1,"totalBytesPerSecond":2097152.0,"transfers":[{"id":"6f1c…","fileName":"lecture-01.mp4","clientId":"c_4be1a09f3d27","transferId":"dl-42","status":"active",…,"bytesExpected":52428800,"bytesSent":15728640,"currentBytesPerSecond":2097152.0}],"windows":[{"seconds":5,…},{"seconds":60,…}]}
```

* `retry: 2000`: the browser reconnects 2 s after a lost connection.
* `id`: increasing number of the snapshot; a gap means the client was too slow and older snapshots were dropped.
* `generatedAt`: when the snapshot was built; `sampledAt`: end of the sample the speeds and windows come from
  (older than `generatedAt` in an extra snapshot after a session change).
* `data`: one `MonitoringSnapshot` ([JSON Schema](api/schemas/MonitoringSnapshot.schema.json)) with the windows
  ([`MonitoringWindow`](api/schemas/MonitoringWindow.schema.json)). About 0.8 KB plus 0.4 KB per active transfer.

Current state without the stream: `GET /api/admin/monitoring/snapshot` returns the latest snapshot as plain JSON
(the same as the latest stream event, already built, so it costs nothing); `GET /api/admin/stats` gives the totals
from the journal and `GET /api/admin/sessions?status=active` the active sessions. A new stream subscriber receives
the current snapshot immediately.

## Processing

| Metric | Definition | Code |
|---|---|---|
| Total speed | Bytes sent by the server in the last interval ÷ interval length (monotonic clock). Includes sessions that ended inside the interval | `MetricsSample.TotalBytesPerSecond` |
| Session speed | Bytes of the session since the previous sample ÷ interval | `TransferSession.SampleSpeed` |
| Window average speed | Bytes in the window ÷ measured time in the window | `SlidingWindowAggregator.Aggregate` |
| Window peak speed | Highest one-second total speed in the window | same |
| p95 session speed | 95th percentile (nearest rank) of all one-second speeds of single sessions in the window; shows whether individual clients get good speed even when the total looks fine | `SlidingWindowAggregator.Percentile` |
| Peak concurrency | Highest number of simultaneous sessions in the window | same |
| Error rate | Failed ÷ ended sessions in the window (interrupted transfers are not errors: the user paused or left) | `StatisticsRules.ErrorRate` |

Windows: the last 5 s (what is happening now, smooths single-second spikes) and the last 60 s (the trend, the same
span as the speed chart). Samples older than 60 s are dropped, so memory stays constant. Right after start-up
`coveredSeconds` shows how much of a window is actually measured. The snapshot lists only active sessions (filter);
sessions refused before any data are counted as failed but never appear as transfers.

## Technology choices

| Decision | Chosen | Alternatives and why not |
|---|---|---|
| Push channel | **Server-Sent Events** | WebSocket: two-way, needs its own protocol and reconnection logic; the dashboard only receives. SSE is plain HTTP (works through nginx and Caddy, same port, same token check, same rate limit), and `EventSource` reconnects by itself. Long polling: a request per update, higher latency |
| Message broker | **None (in-process)** | Kafka, RabbitMQ, Redis Streams solve delivery between processes. Here producer and consumer are one process and the events need no durability (the journal keeps the sessions); a broker would add a network hop, a container and a failure point without benefit for one server instance. See scaling |
| Live state storage | **In memory** (counters, 60 samples, active sessions) | A time-series database (InfluxDB, Prometheus) pays off for long retention and many series; the live view needs one minute. The BA keeps Prometheus as an optional extension (section 2.4) |
| History | **SQLite journal** of sessions | Needed for statistics, export and restart (NFR-08), see [backend.md](backend.md#database) |
| Fan-out | **`System.Threading.Channels`, bounded, DropOldest** | A slow client must never block the timer or other clients; every snapshot is complete, so dropping old ones loses nothing |
| Serialisation | **Once per frame** | Each subscriber copies the ready JSON and writes a short `id`/`event` header; cost does not grow with the snapshot size × clients |

## Scaling

* **Many dashboard clients.** The snapshot is serialised once; each connection costs one small queue and one write
  per snapshot. Measured below with 100 simultaneous clients.
* **Many transfers.** Ingestion is two atomic adds per block; sampling is linear in the number of *active* sessions
  (once per second, not per event); extra snapshots after session changes are limited to five per second.
  NFR-05 asks for 20 simultaneous sessions.
* **Several server instances** (not needed for the diploma, but the design allows it): each instance keeps its own
  counters, so the pipeline would publish its samples to a shared channel (Redis pub/sub or NATS) and one
  aggregator would merge them before building the snapshot; `IMetricsSampleObserver` is the place to plug this in.
  For dashboards, any instance can serve the stream because every snapshot is complete (no sticky sessions).
* **Many dashboards across sites.** Put the stream behind a CDN or a fan-out proxy that supports SSE; the
  `retry`/`id` fields and complete snapshots make this safe.

## Security and integrity

* **Access.** The stream is an administrator endpoint: token required (`Authorization: Bearer`, or `access_token`
  for `EventSource`, accepted on the stream only; compared by SHA-256 hash), rate limit 300 requests/min per client
  IP (taken from `X-Forwarded-For` only as set by the project's own proxies, so it cannot be faked), `401` with
  Problem Details.
  The web app signs out when the token stops working ([`useLiveMonitoring.ts`](../admin/src/features/live/useLiveMonitoring.ts)).
* **Token in the URL.** `EventSource` cannot send headers; nginx and Caddy do not write the stream URL into access
  logs, and the public instance uses HTTPS only: its plain HTTP ports are bound to the host
  ([deploy/README.md](../deploy/README.md)).
* **Personal data.** Client ids are personal data when linked to a device (BA 2.8). They are pseudonymised with
  HMAC-SHA-256 and a server key (`CLIENT_ID_KEY`): `c_` + 12 hex characters, in the stream, in the REST API, in
  exports and in logs. The same id gives the same pseudonym, so sessions of one client can still be grouped; without
  the key it cannot be reversed (a plain hash of an 8-character id could be brute-forced in minutes). Discarding the
  key makes all pseudonyms anonymous. File contents and IP addresses are never part of the stream
  ([`ClientIdMasker.cs`](../server/src/FileStreaming.Application/Privacy/ClientIdMasker.cs)).
* **Integrity.** Counters only grow and are updated atomically; snapshots are built and published one at a time
  (the timer and session changes share one lock), every snapshot is complete, and `id` numbers grow by one, so a
  gap reveals dropped snapshots.

## Fault tolerance

| Failure | Behaviour |
|---|---|
| Network drop between browser and server | `EventSource` reconnects after 2 s (`retry`); the header shows **Reconnecting…**, a banner says since when the live data is missing, the tiles fall back to the statistics and the live cards show "Waiting for the live stream…", so old numbers are never shown as if they were current; the first event after reconnecting is a complete snapshot, nothing has to be replayed |
| Silent connection (half-open TCP, stalled proxy: no error, no data) | The server sends a snapshot every second, so after 5 s without one the app treats the stream as lost and reconnects the same way ([`useLiveMonitoring.ts`](../admin/src/features/live/useLiveMonitoring.ts)) |
| Server restarting behind nginx (the reconnection gets `502`) | Browsers close an `EventSource` for good after an HTTP error, so the app opens a new stream itself after 1 s, 2 s, 4 s … at most 15 s, with random spread so that many dashboards do not reconnect at once ([`reconnect.ts`](../admin/src/features/live/reconnect.ts), e2e test *the dashboard opens a new live stream by itself…*) |
| Token changed or expired | On a stream error the app checks the token once per 10 s; on `401` it closes the stream and returns to sign-in with a message |
| Slow client | Its queue keeps the 4 newest snapshots; older ones are dropped (visible as an `id` gap); the server and other clients are not slowed down |
| Error in an aggregation step | The observer is skipped for that sample and the error is logged (event 2101); the stream continues |
| Error in a timer tick | Logged; the next tick runs normally |
| Server restart (`docker compose restart`) | Open streams end at once instead of holding up the stop; transfers still running after 5 s are aborted and saved as `interrupted` with their bytes; the dashboard reconnects by itself |
| Server crash | Docker restarts the container (`restart: unless-stopped`); sessions left `active` are closed as `interrupted` (NFR-08) |
| System clock adjusted | Speeds and window membership use the monotonic interval lengths, so a clock step does not move samples in or out of a window |
| Malformed event | Ignored by the client with a warning in the console; the next snapshot replaces it |

## Visualisation

The dashboard ([`DashboardPage.tsx`](../admin/src/pages/dashboard/DashboardPage.tsx)) updates in place with every
snapshot (every second and at once when a transfer starts or ends):
tiles (active transfers with the peak of the last minute, total speed with the one-minute average, error rate of the
last minute), a throughput chart of the last 60 samples, the sliding-windows table (every metric for the last 5 s
and the last minute side by side) and the table of transfers in progress with progress bars and current speeds. The header shows the stream state (Live / Connecting… / Reconnecting… / Offline).
State lives in one place (Jotai atoms), so every view shows the same snapshot; the chart keeps a fixed buffer of 60
points, one per sample (extra snapshots and the repeated snapshot after a reconnect add no point), so it moves
smoothly and memory does not grow.

## Measurements

[`tools/sse_latency.py`](../tools/sse_latency.py) measures, on the running system:

1. **Delivery latency** with 100 simultaneous stream clients: from `generatedAt` of each snapshot to the moment a
   client reads it.
2. **Event to client** (K3 without the browser's render frame): it starts real downloads at random moments and
   measures the time until the transfer appears in the stream, then stops them and measures the time until they
   disappear.

It runs in GitHub Actions (job `containers`, through the web app's nginx and directly) against the containers of
`docker-compose.yml` while a 5 MB/s download is running, and fails the build if the delivery p95 exceeds 1 s or the
event-to-client median exceeds 1 s. Results: job summary and artifact `container-measurements`.

<!-- REALTIME-MEASUREMENTS:START -->
Three CI runs: two of 4 Dec 2026 (#5, #6) and one of 15 Dec 2026 with the pinned base images (GitHub-hosted runner,
containers of `docker-compose.yml`, a 5 MB/s download running):

| Delivery latency, 100 clients for 20 s | Run | Snapshots received | Per client per second | Skipped | p50, ms | p95, ms | p99, ms | max, ms |
|---|---|---|---|---|---|---|---|---|
| Directly from the server (`:8080`) | 4 Dec, #5 | 2 000 | 1.0 | 0 | 4.8 | 8.1 | 14.5 | 15.5 |
| | 4 Dec, #6 | 2 000 | 1.0 | 0 | 4.6 | 6.9 | 7.5 | 8.0 |
| | 15 Dec | 2 000 | 1.0 | 0 | 5.0 | 8.0 | 12.6 | 13.5 |
| Through the web app's nginx (`:3000`, the browser's path; probes running) | 4 Dec, #5 | 3 600 | 1.8 | 0 | 4.8 | 8.4 | 10.5 | 12.8 |
| | 4 Dec, #6 | 3 000 | 1.5 | 0 | 4.6 | 7.7 | 10.0 | 11.0 |
| | 15 Dec | 3 600 | 1.8 | 0 | 5.1 | 9.6 | 11.7 | 13.0 |

| Event to client, real downloads (10 probes per run) | Run | p50, ms | p95 = max, ms |
|---|---|---|---|
| Session started → visible in the stream | 4 Dec, #5 | 10.6 | 858 |
| | 4 Dec, #6 | 9.3 | 902 |
| | 15 Dec | 15.1 | 1 134 |
| Download stopped → gone from the stream | 4 Dec, #5 | 8.5 | 986 |
| | 4 Dec, #6 | 828 | 958 |
| | 15 Dec | 9.1 | 846 |

* Every client received every snapshot, none was skipped: 100 subscribers do not slow the stream down. Through nginx
  each client received more than one snapshot per second because the probes started and stopped transfers: every
  change was pushed at once in an extra snapshot.
* Delivery takes about 5 ms (p99 at most 15 ms) in all three runs.
* **A started transfer** reaches the clients in 9–15 ms (median of each run). The slowest probe of each run took
  0.86 s, 0.90 s and 1.13 s: its change fell into the 200 ms gap after another extra snapshot, so it was carried by
  the next regular snapshot, up to one second later; in the slowest case the start of the session itself (opening
  the file, writing the journal row) added the rest.
* **A stopped transfer** reached the clients in about 9 ms (median) in two runs and in 0.83 s in one. The spread
  comes from how the server *learns* that a client has gone, not from the stream: to keep the transfer active the
  probe does not read the body, so the server is blocked writing into a full network buffer and notices the closed
  connection only when nginx and TCP report it, which took from milliseconds to about a second in these runs. A real
  client that reads the data (the Android app, a browser, curl) is noticed at the next write. Once the server knows,
  the change is pushed at once.
* **K3 / NFR-06 are met in all three runs**: the median is at most 15 ms for a started transfer and below 1 s for
  every event type; p95 is reported (0.85–1.13 s, the slowest of ten probes). Measured without the browser's render
  frame (≈ 16 ms).
* The first event of each connection is the snapshot that is current at connect time and can be up to one second
  old by design; the script reports it separately (p50 72–158 ms) and does not count it above.
<!-- REALTIME-MEASUREMENTS:END -->

Run locally (Docker running, token from `.env`, a large file in `data/files`):

```bash
python tools/sse_latency.py --url http://localhost:3000 --token <ADMIN_TOKEN> --clients 100 --seconds 20 \
    --probe-file <large file> --probes 10
```

## How to verify

| Claim | How to check |
|---|---|
| Real events in near real time | `docker compose up -d`, sign in at <http://localhost:3000>, start `curl -o NUL --limit-rate 5M -H "X-Client-Id: test" http://localhost:8080/api/files/<file>/content` (Linux/macOS: `-o /dev/null`): the transfer appears at once with growing progress, the speed tile shows ≈ 5 MB/s |
| Session end at once | Stop curl (Ctrl+C): the transfer disappears at once, "Last 5 s" shows it as interrupted within a second |
| Current state without the stream | `curl -H "Authorization: Bearer <token>" http://localhost:8080/api/admin/monitoring/snapshot` |
| Errors in windows | `curl http://localhost:8080/api/files/missing.bin/content` several times: "Error rate, last minute" rises, the windows table counts the failures |
| Raw stream format | `curl -N -H "Authorization: Bearer <token>" http://localhost:8080/api/admin/monitoring/stream` shows `retry`, `id`, `event` and `data` lines, one snapshot per second |
| Pseudonymised client ids | The stream and the sessions page show `c_…` instead of `test`; `curl … /api/admin/export/sessions` contains no `test` |
| Reconnection, no stale data | `docker compose restart server`: the header shows Reconnecting… with a banner and no live values, then Live again; the dashboard continues without reload |
| Processing isolated and tested | [`Application/Monitoring`](../server/src/FileStreaming.Application/Monitoring); `dotnet test server/tests/FileStreaming.UnitTests` (sampler, windows, percentile, pipeline, extra snapshots and their limit, masking) |
| Latency with 100 clients | GitHub Actions → CI → job `containers` → summary "Live stream latency" |

## Limitations

* One server instance; the scaling path above is described, not built.
* Window aggregates live in memory and start empty after a restart (the session history is in the journal).
* Session speeds are measured per one-second sample: a session that starts in the middle of an interval shows a
  lower speed in its first sample, and peak concurrency counts the sessions active at the sampling moments.
* After a crash (not a clean stop) the bytes of the sessions that were active are lost; the sessions are kept as
  `interrupted`.
* The latency measurement needs client and server on the same clock (true in CI and on one PC).
* With Docker Desktop on Windows/macOS the port proxy reads ahead of slow clients, so server-side byte counters run
  ahead of what the client has received ([containers.md](containers.md#docker-desktop-and-transfer-metrics));
  experiments use a Linux host or the server without Docker.
