#!/usr/bin/env bash
# Container metrics for docs/containers.md: build time, image size, rebuild time after a code change, cold start
# (container start -> first successful /health) and memory, for the baseline and the optimised server image and
# for the admin image. Runs in GitHub Actions (job "containers") and locally (Linux, macOS, Git Bash on Windows).
#
#   tools/measure_containers.sh [output-dir]      default output-dir: measurements
#
# Requires: docker (with BuildKit), curl. Writes <output-dir>/containers.json and <output-dir>/containers.md.
set -euo pipefail

OUT="${1:-measurements}"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"
mkdir -p "$OUT"

# Milliseconds of a monotonic clock (time since boot): unlike the wall clock it never jumps when the runner
# synchronises its time, which once produced a negative cold start. Falls back to the wall clock without /proc.
ms() { if [ -r /proc/uptime ]; then awk '{ printf "%d", $1 * 1000 }' /proc/uptime; else date +%s%3N; fi; }
seconds() { awk -v ms="$1" 'BEGIN { printf "%.1f", ms / 1000 }'; }
mib() { awk -v b="$1" 'BEGIN { printf "%.1f", b / 1048576 }'; }
size_of() { docker image inspect -f '{{.Size}}' "$1"; }

build() { # name dockerfile context [--no-cache] -> milliseconds
  local name=$1 file=$2 context=$3 cache=${4:-}
  local start; start=$(ms)
  DOCKER_BUILDKIT=1 docker build $cache -q -f "$file" -t "$name" "$context" > /dev/null
  echo $(( $(ms) - start ))
}

rebuild_after_change() { # name dockerfile context -> milliseconds of a cached rebuild after a source change
  local file=server/src/FileStreaming.Server/Program.cs
  cp "$file" "$OUT/Program.cs.bak"
  echo "// measurement $(date +%s%N)" >> "$file"
  local took; took=$(build "$1" "$2" "$3")
  cp "$OUT/Program.cs.bak" "$file" && rm "$OUT/Program.cs.bak"
  echo "$took"
}

cold_start() { # image port extra-docker-args... -> milliseconds until /health (or /healthz) answers 200
  local image=$1 port=$2 path=$3; shift 3
  docker rm -f fsm-measure > /dev/null 2>&1 || true
  local start; start=$(ms)
  docker run -d --name fsm-measure -p "$port:8080" "$@" "$image" > /dev/null
  for _ in $(seq 1 600); do
    if curl -fs -o /dev/null "http://127.0.0.1:$port$path"; then
      echo $(( $(ms) - start )); return 0
    fi
    sleep 0.05
  done
  docker logs fsm-measure >&2; echo "timeout" >&2; return 1
}

memory_mib() { # container -> used memory in MiB
  docker stats --no-stream --format '{{.MemUsage}}' "$1" | awk '{ v=$1; u=v; gsub(/[0-9.]/,"",u); gsub(/[A-Za-z]/,"",v);
    if (u=="GiB") v*=1024; else if (u=="KiB") v/=1024; else if (u=="B") v/=1048576; printf "%.1f", v }'
}

server_metrics() { # label image -> JSON object
  local label=$1 image=$2 data; data=$(mktemp -d)
  head -c 52428800 /dev/urandom > "$data/sample-50mb.bin" 2>/dev/null || dd if=/dev/urandom of="$data/sample-50mb.bin" bs=1M count=50 2>/dev/null
  local cold; cold=$(cold_start "$image" 18080 /health -e Admin__Token=measure-token \
    -e Storage__Path=/data/files -v "$data:/data/files:ro")
  sleep 5
  local idle; idle=$(memory_mib fsm-measure)
  # Load: 20 parallel downloads of a 50 MB file (NFR-05 scale), peak memory sampled while they run.
  for _ in $(seq 1 20); do curl -fs -o /dev/null "http://127.0.0.1:18080/api/files/sample-50mb.bin/content" & done
  local peak=0 m
  for _ in $(seq 1 10); do m=$(memory_mib fsm-measure); peak=$(awk -v a="$peak" -v b="$m" 'BEGIN { print (b > a) ? b : a }'); sleep 0.3; done
  wait
  docker rm -f fsm-measure > /dev/null; rm -rf "$data"
  printf '{"label":"%s","coldStartMs":%s,"idleMemoryMiB":%s,"peakMemoryMiB":%s}' "$label" "$cold" "$idle" "$peak"
}

echo "Building images without cache..." >&2
base_build=$(build fsm-server:baseline server/Dockerfile.baseline . --no-cache)
opt_build=$(build fsm-server:optimised server/Dockerfile . --no-cache)
admin_build=$(build fsm-admin:measure admin/Dockerfile admin --no-cache)

echo "Rebuilding after a one-line code change (with cache)..." >&2
base_rebuild=$(rebuild_after_change fsm-server:baseline server/Dockerfile.baseline .)
opt_rebuild=$(rebuild_after_change fsm-server:optimised server/Dockerfile .)

base_size=$(size_of fsm-server:baseline); opt_size=$(size_of fsm-server:optimised); admin_size=$(size_of fsm-admin:measure)

echo "Cold start and memory..." >&2
base_run=$(server_metrics baseline fsm-server:baseline)
opt_run=$(server_metrics optimised fsm-server:optimised)
admin_cold=$(cold_start fsm-admin:measure 18081 /healthz -e API_UPSTREAM=127.0.0.1:9)
sleep 3; admin_mem=$(memory_mib fsm-measure); docker rm -f fsm-measure > /dev/null

field() { echo "$1" | sed -E "s/.*\"$2\":([0-9.]+).*/\1/"; }

cat > "$OUT/containers.json" <<JSON
{
  "measuredAt": "$(date -u +%Y-%m-%dT%H:%M:%SZ)",
  "host": "$(uname -sm)",
  "docker": "$(docker version -f '{{.Server.Version}}' 2>/dev/null || echo unknown)",
  "server": {
    "baseline": { "buildMs": $base_build, "rebuildAfterChangeMs": $base_rebuild, "sizeBytes": $base_size, "run": $base_run },
    "optimised": { "buildMs": $opt_build, "rebuildAfterChangeMs": $opt_rebuild, "sizeBytes": $opt_size, "run": $opt_run }
  },
  "admin": { "buildMs": $admin_build, "sizeBytes": $admin_size, "coldStartMs": $admin_cold, "idleMemoryMiB": $admin_mem }
}
JSON

cat > "$OUT/containers.md" <<MD
### Container measurements ($(date -u +%Y-%m-%d), $(uname -sm), Docker $(docker version -f '{{.Server.Version}}' 2>/dev/null || echo unknown))

| Metric | Server, baseline | Server, optimised | Admin web app |
|---|---|---|---|
| Build without cache, s | $(seconds "$base_build") | $(seconds "$opt_build") | $(seconds "$admin_build") |
| Rebuild after a one-line code change, s | $(seconds "$base_rebuild") | $(seconds "$opt_rebuild") | — |
| Image size, MiB | $(mib "$base_size") | $(mib "$opt_size") | $(mib "$admin_size") |
| Cold start to first healthy response, s | $(seconds "$(field "$base_run" coldStartMs)") | $(seconds "$(field "$opt_run" coldStartMs)") | $(seconds "$admin_cold") |
| Memory when idle, MiB | $(field "$base_run" idleMemoryMiB) | $(field "$opt_run" idleMemoryMiB) | $admin_mem |
| Peak memory, 20 parallel 50 MB downloads, MiB | $(field "$base_run" peakMemoryMiB) | $(field "$opt_run" peakMemoryMiB) | — |
MD

cat "$OUT/containers.md"
