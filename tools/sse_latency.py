#!/usr/bin/env python3
"""Latency of the live monitoring stream with many simultaneous clients (docs/realtime.md, BA K3 and NFR-06).

1. Delivery: opens N Server-Sent Events connections to /api/admin/monitoring/stream at once and, for every
   snapshot, measures the delay from the moment the server generated it (field generatedAt) to the moment the
   client read it. Client and server must use the same clock (same host, as in CI).
2. Event to client (--probe-file): starts real downloads at random moments and measures how long it takes until
   the transfer appears in the stream (session started) and, after the download is stopped, until it disappears
   (session ended). This includes the wait for the next one-second sample, so it is the K3 value without the
   browser's render time.

    python3 tools/sse_latency.py --url http://127.0.0.1:3000 --token <ADMIN_TOKEN> --clients 100 --seconds 20 \
        --probe-file big.bin --probes 10

Standard library only. Prints Markdown tables; --json writes the raw summary.
"""

from __future__ import annotations

import argparse
import http.client
import json
import random
import statistics
import threading
import time
import urllib.parse
from dataclasses import dataclass, field
from datetime import datetime, timezone


@dataclass
class ClientResult:
    latencies_ms: list[float] = field(default_factory=list)
    initial_age_ms: float | None = None  # age of the first snapshot, which is the latest one at connect time
    skipped: int = 0  # snapshots this client did not get (gaps in the event ids)
    retry_seen: bool = False
    error: str | None = None


def parse_time(value: str) -> float:
    # .NET writes up to 7 fractional digits; Python's fromisoformat accepts at most 6.
    head, _, rest = value.partition(".")
    if rest:
        count = len(rest) - len(rest.lstrip("0123456789"))
        digits, zone = rest[:count], rest[count:]
        value = f"{head}.{digits[:6]}{zone}"
    return datetime.fromisoformat(value.replace("Z", "+00:00")).timestamp()


def run_client(base: urllib.parse.SplitResult, token: str, until: float, start: threading.Barrier,
               result: ClientResult) -> None:
    path = "/api/admin/monitoring/stream?access_token=" + urllib.parse.quote(token)
    try:
        start.wait()
        connection = connection_for(base, timeout=10)
        connection.request("GET", path, headers={"Accept": "text/event-stream"})
        response = connection.getresponse()
        if response.status != 200:
            result.error = f"HTTP {response.status}"
            return

        last_id: int | None = None
        current_id: int | None = None
        while time.time() < until:
            line = response.readline()  # decodes chunked transfer encoding
            if not line:
                result.error = "stream closed by the server"
                return
            text = line.decode("utf-8").rstrip("\r\n")
            received = time.time()
            if text.startswith("retry:"):
                result.retry_seen = True
            elif text.startswith("id:"):
                current_id = int(text[3:].strip())
            elif text.startswith("data:"):
                snapshot = json.loads(text[5:].strip())
                delay = (received - parse_time(snapshot["generatedAt"])) * 1000
                if result.initial_age_ms is None:
                    # The first event is the latest snapshot at connect time (up to 1 s old by design), not a new
                    # one: it is reported separately and not counted as delivery latency.
                    result.initial_age_ms = delay
                else:
                    result.latencies_ms.append(delay)
                if last_id is not None and current_id is not None and current_id > last_id + 1:
                    result.skipped += current_id - last_id - 1
                last_id = current_id
        connection.close()
    except Exception as exc:  # report every failure per client instead of stopping the run
        result.error = f"{type(exc).__name__}: {exc}"


class Observer:
    """One extra stream connection that records when each transfer id appears in and disappears from snapshots."""

    def __init__(self, base: urllib.parse.SplitResult, token: str) -> None:
        self.base, self.token = base, token
        self.lock = threading.Lock()
        self.seen: dict[str, float] = {}
        self.gone: dict[str, float] = {}
        self.stop = False

    def run(self) -> None:
        connection = connection_for(self.base, timeout=10)
        connection.request("GET", "/api/admin/monitoring/stream?access_token=" + urllib.parse.quote(self.token))
        response = connection.getresponse()
        while not self.stop:
            line = response.readline()
            if not line:
                return
            text = line.decode("utf-8")
            if not text.startswith("data:"):
                continue
            now = time.time()
            active = {t.get("transferId") for t in json.loads(text[5:])["transfers"]}
            with self.lock:
                for transfer in active:
                    self.seen.setdefault(transfer, now)
                for transfer in list(self.seen):
                    if transfer not in active and transfer not in self.gone:
                        self.gone[transfer] = now

    def wait(self, table: dict[str, float], transfer: str, timeout: float = 5) -> float | None:
        deadline = time.time() + timeout
        while time.time() < deadline:
            with self.lock:
                if transfer in table:
                    return table[transfer]
            time.sleep(0.005)
        return None


def connection_for(base: urllib.parse.SplitResult, timeout: float) -> http.client.HTTPConnection:
    connection_type = http.client.HTTPSConnection if base.scheme == "https" else http.client.HTTPConnection
    return connection_type(base.hostname, base.port, timeout=timeout)


def run_probes(base: urllib.parse.SplitResult, observer: Observer, file_name: str, probes: int,
               started: list[float], ended: list[float], errors: list[str]) -> None:
    run_id = random.randrange(16**6)
    for index in range(probes):
        # Random moments, so the events fall anywhere inside the one-second sampling interval.
        time.sleep(random.uniform(0.3, 1.3))
        transfer = f"probe-{run_id:06x}-{index}"
        connection = connection_for(base, timeout=10)
        try:
            began = time.time()
            connection.request("GET", f"/api/files/{urllib.parse.quote(file_name)}/content",
                               headers={"X-Transfer-Id": transfer})
            connection.getresponse()  # headers only: the body is not read, so the transfer stays active
            appeared = observer.wait(observer.seen, transfer)
            if appeared is None:
                errors.append(f"{transfer} did not appear in the stream")
                continue
            started.append((appeared - began) * 1000)
            time.sleep(random.uniform(0.3, 1.3))
            stopped = time.time()
        finally:
            connection.close()  # the client goes away: the server ends the session as interrupted
        disappeared = observer.wait(observer.gone, transfer)
        if disappeared is None:
            errors.append(f"{transfer} did not end in the stream")
        else:
            ended.append((disappeared - stopped) * 1000)


def summarise(values: list[float]) -> dict[str, float]:
    if not values:
        return {}
    return {"p50": round(statistics.median(values), 1), "p95": round(percentile(values, 0.95), 1),
            "max": round(max(values), 1)}


def percentile(values: list[float], p: float) -> float:
    ordered = sorted(values)
    rank = max(1, min(len(ordered), int(-(-p * len(ordered) // 1))))  # nearest rank
    return ordered[rank - 1]


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--url", default="http://127.0.0.1:8080", help="base address of the server or the web app")
    parser.add_argument("--token", required=True, help="administrator token")
    parser.add_argument("--clients", type=int, default=100)
    parser.add_argument("--seconds", type=float, default=20)
    parser.add_argument("--label", default="", help="text for the table heading")
    parser.add_argument("--json", help="write the summary to this file")
    parser.add_argument("--max-p95-ms", type=float, help="exit with 1 if the 95th percentile is higher")
    parser.add_argument("--probe-file", help="catalog file (large enough not to finish) for event-to-client probes")
    parser.add_argument("--probes", type=int, default=10)
    parser.add_argument("--max-event-median-ms", type=float, default=1000,
                        help="exit with 1 if the median event-to-client time is higher (K3: 1 s)")
    args = parser.parse_args()

    base = urllib.parse.urlsplit(args.url)
    results = [ClientResult() for _ in range(args.clients)]
    barrier = threading.Barrier(args.clients)
    until = time.time() + args.seconds
    threads = [threading.Thread(target=run_client, args=(base, args.token, until, barrier, r), daemon=True)
               for r in results]
    for thread in threads:
        thread.start()

    probe_started: list[float] = []
    probe_ended: list[float] = []
    probe_errors: list[str] = []
    observer: Observer | None = None
    if args.probe_file:
        observer = Observer(base, args.token)
        threading.Thread(target=observer.run, daemon=True).start()
        run_probes(base, observer, args.probe_file, args.probes, probe_started, probe_ended, probe_errors)

    for thread in threads:
        thread.join(max(0.0, until - time.time()) + 15)
    if observer:
        observer.stop = True

    latencies = [value for r in results for value in r.latencies_ms]
    connected = sum(1 for r in results if r.latencies_ms)
    errors = [r.error for r in results if r.error]
    summary = {
        "url": args.url,
        "clients": args.clients,
        "connected": connected,
        "seconds": args.seconds,
        "snapshots": len(latencies),
        "snapshotsPerClientPerSecond": round(len(latencies) / max(connected, 1) / args.seconds, 2),
        "skippedSnapshots": sum(r.skipped for r in results),
        "retryFieldSeen": all(r.retry_seen for r in results if r.latencies_ms),
        "initialSnapshotAgeMs": summarise([r.initial_age_ms for r in results if r.initial_age_ms is not None]),
        "latencyMs": {} if not latencies else {
            "p50": round(statistics.median(latencies), 1),
            "p95": round(percentile(latencies, 0.95), 1),
            "p99": round(percentile(latencies, 0.99), 1),
            "max": round(max(latencies), 1),
        },
        "errors": errors[:10],
        "eventToClientMs": {
            "probes": args.probes if args.probe_file else 0,
            "sessionStarted": summarise(probe_started),
            "sessionEnded": summarise(probe_ended),
            "errors": probe_errors,
        },
    }

    latency = summary["latencyMs"]
    print(f"### Live stream latency{(' — ' + args.label) if args.label else ''}\n")
    print("| Clients connected | Snapshots received | Per client per second | Skipped | p50, ms | p95, ms | p99, ms | max, ms |")
    print("|---|---|---|---|---|---|---|---|")
    print(f"| {connected} of {args.clients} | {len(latencies)} | {summary['snapshotsPerClientPerSecond']} | "
          f"{summary['skippedSnapshots']} | {latency.get('p50', '—')} | {latency.get('p95', '—')} | "
          f"{latency.get('p99', '—')} | {latency.get('max', '—')} |")
    initial = summarise([r.initial_age_ms for r in results if r.initial_age_ms is not None])
    print(f"\nFirst event of each connection (the current snapshot, up to 1 s old by design): "
          f"p50 {initial.get('p50', '—')} ms, max {initial.get('max', '—')} ms; not included above.")
    if errors:
        print(f"\nErrors ({len(errors)}): " + "; ".join(errors[:5]))

    if args.probe_file:
        print("\n| Event to client (real downloads) | Probes | p50, ms | p95, ms | max, ms |")
        print("|---|---|---|---|---|")
        for name, values in (("Session started → visible in the stream", probe_started),
                             ("Download stopped → gone from the stream", probe_ended)):
            stats = summarise(values)
            print(f"| {name} | {len(values)} | {stats.get('p50', '—')} | {stats.get('p95', '—')} | {stats.get('max', '—')} |")
        if probe_errors:
            print(f"\nProbe errors: " + "; ".join(probe_errors))
    print()

    if args.json:
        with open(args.json, "w", encoding="utf-8") as file:
            json.dump(summary, file, indent=2)

    if connected < args.clients:
        return 1
    if args.probe_file:
        if probe_errors or not probe_started:
            return 1
        if statistics.median(probe_started + probe_ended) > args.max_event_median_ms:
            return 1
    if args.max_p95_ms is not None and latency and latency["p95"] > args.max_p95_ms:
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
