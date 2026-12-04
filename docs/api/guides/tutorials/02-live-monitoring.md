# Tutorial 2: live monitoring, statistics and export

**Goal:** show live server load on a dashboard, read error statistics, and export the sessions of an
experiment for analysis (user stories US-4.1, US-4.3, US-5.2, US-5.3).

**You need:** the server running and the administrator token ([Getting Started](../getting-started.md)).
In the commands below, `$TOKEN` is that token:

```bash
export TOKEN=my-long-random-token        # PowerShell: $TOKEN = "my-long-random-token"
```

## Step 1. Watch the live stream in the terminal

```bash
curl -N -H "Authorization: Bearer $TOKEN" http://localhost:8080/api/admin/monitoring/stream
```

`-N` turns off buffering. You get the reconnect delay, one event at once and then one per second:

```text
retry: 2000

id: 17
event: snapshot
data: {"generatedAt":"2026-11-24T12:00:01+00:00","activeSessions":0,"totalBytesPerSecond":0.0,"transfers":[],"windows":[{"seconds":5, … },{"seconds":60, … }]}
```

In a second terminal, start a download (`curl -o NUL http://localhost:8080/api/files/archive.zip/content`
on Windows, `-o /dev/null` elsewhere). The next events show it:

```text
id: 18
event: snapshot
data: {"generatedAt":"…","activeSessions":1,"totalBytesPerSecond":2097152.0,"transfers":[{"fileName":"archive.zip","status":"active","bytesSent":15728640,"bytesExpected":300000000,"currentBytesPerSecond":2097152.0, … }]}
```

Each `data` line is a `MonitoringSnapshot` (schema: [reference](../../reference/openapi.yaml), [JSON Schema](../../schemas/MonitoringSnapshot.schema.json)).
`windows` holds the aggregates of the last 5 s and the last 60 s (average and peak speed, sessions started and
ended, error rate; see [`MonitoringWindow`](../../schemas/MonitoringWindow.schema.json)); `id` grows by one per
snapshot, so a gap shows that your client skipped snapshots. Client ids appear only as pseudonyms (`c_…`).

## Step 2. Show it on a web page

Browsers read Server-Sent Events with `EventSource`. `EventSource` cannot send headers, so pass the token
as `access_token` (use this only over HTTPS outside a local test setup):

```html
<p>Active: <b id="active">–</b>, total speed: <b id="speed">–</b> MB/s</p>
<ul id="transfers"></ul>
<script>
  const token = prompt("Administrator token");
  const source = new EventSource(`http://localhost:8080/api/admin/monitoring/stream?access_token=${encodeURIComponent(token)}`);

  source.addEventListener("snapshot", (event) => {
    const s = JSON.parse(event.data);
    document.getElementById("active").textContent = s.activeSessions;
    document.getElementById("speed").textContent = (s.totalBytesPerSecond / 1048576).toFixed(1);
    // textContent, not innerHTML: file names come from clients and must not be interpreted as HTML.
    document.getElementById("transfers").replaceChildren(...s.transfers.map(t => {
      const li = document.createElement("li");
      const percent = t.bytesExpected > 0 ? Math.round(100 * t.bytesSent / t.bytesExpected) : 100;
      li.textContent = `${t.fileName}: ${percent} %`;
      return li;
    }));
  });

  source.onerror = () => console.warn("Stream lost; EventSource reconnects automatically.");
</script>
```

A ready-to-open version of this page is [`examples/live-dashboard.html`](../../examples/live-dashboard.html); the
full admin web app (`admin/` in the repository) uses the same stream.

Serve the page from the same origin as the API: the server sends no CORS headers, so a page opened from a file or
from another port cannot read the stream. The admin web app (<http://localhost:3000>) is the complete version of
this page and already runs on the API's origin through its nginx.
`EventSource` reconnects by itself after a network error; the first event after reconnecting is a full snapshot,
so the page never needs to merge partial updates.

## Step 3. Read the error statistics

```bash
curl -H "Authorization: Bearer $TOKEN" \
  "http://localhost:8080/api/admin/stats?from=2026-11-24T00:00:00Z&to=2026-11-25T00:00:00Z"
```

```json
{"activeSessions":0,"sessionsTotal":30,"completed":19,"interrupted":8,"failed":3,"errorRate":0.1,
 "bytesSentTotal":734003200,"errorsByType":{"file_not_found":2,"range_not_satisfiable":1}, "...": "..."}
```

`errorRate` = failed / finished sessions. Interrupted sessions (pause, cancel, drop) are not errors.
If `from` is not earlier than `to`, the answer is `400` with `code: validation_failed` and the field in `errors`.

To page through the sessions behind these numbers, use `GET /api/admin/sessions?limit=50&offset=0` and read the
total from the `X-Total-Count` header ([pagination](../pagination-and-limits.md)).

## Step 4. Run a baseline without monitoring (experiment E-0)

To measure what monitoring costs, compare downloads with monitoring on and off:

```bash
curl -X PUT -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"enabled": false}' http://localhost:8080/api/admin/monitoring
```

```json
{"enabled":false}
```

While it is off, downloads have no `X-Session-Id` and are not recorded. Run your timed downloads, then
switch it back with `{"enabled": true}`.

## Step 5. Export the sessions

```bash
curl -OJ -H "Authorization: Bearer $TOKEN" "http://localhost:8080/api/admin/export/sessions?format=csv"
```

`-OJ` saves the file under the server's name, e.g. `sessions-20261124-120000.csv`:

```csv
id,transferId,clientId,fileName,status,statusCode,errorCode,rangeStart,rangeEnd,bytesExpected,bytesSent,startedAt,endedAt,durationMs,averageBytesPerSecond
6f1c2d3e-…,dl-1,c_9e0d41b7a2c5,archive.zip,completed,206,,120000000,299999999,180000000,180000000,2026-11-24T11:59:54.0000000+00:00,2026-11-24T12:01:20.0000000+00:00,86000,2093023.3
```

Use `format=json` for the same data as a JSON array of `Session` objects. The CSV opens directly in
Excel or `pandas.read_csv`; numbers use a dot as decimal separator.

## What you have learned

* `/api/admin/monitoring/stream` pushes a full snapshot every second (refresh ≤ 1 s, NFR-06).
* `EventSource` + `access_token` is enough for a browser dashboard.
* `/api/admin/stats` gives error frequency by type for a period.
* The monitoring switch gives the plain-HTTP baseline; the export gives the data for analysis.
