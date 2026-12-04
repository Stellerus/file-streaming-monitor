#!/usr/bin/env bash
# Container metrics for docs/containers.md: build time, image size, rebuild time after a code change, cold start
# (container start -> first successful health response) and memory, for the baseline ("before") and the optimised
# ("after") image of both services. Runs in GitHub Actions (job "containers") and locally (Linux, macOS, Git Bash).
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
# synchronises its time, which once produced a negative cold start. Without /proc (macOS) python3 provides one.
ms() {
  if [ -r /proc/uptime ]; then awk '{ printf "%d", $1 * 1000 }' /proc/uptime
  else python3 -c 'import time; print(int(time.monotonic() * 1000))'; fi
}
seconds() { awk -v ms="$1" 'BEGIN { printf "%.1f", ms / 1000 }'; }
mib() { awk -v b="$1" 'BEGIN { printf "%.1f", b / 1048576 }'; }
# Size as reported by `docker image inspect` (.Size). With the containerd image store (Docker 29) this is the
# size of the image content; `docker image ls` may show a larger "disk usage" figure including unpacked layers.
size_of() { docker image inspect -f '{{.Size}}' "$1"; }

build() { # name dockerfile context [--no-cache] -> milliseconds
  local name=$1 file=$2 context=$3 cache=${4:-}
  local start; start=$(ms)
  DOCKER_BUILDKIT=1 docker build $cache -q -f "$file" -t "$name" "$context" > /dev/null
  echo $(( $(ms) - start ))
}

CHANGED=server/src/FileStreaming.Server/Program.cs
# The rebuild measurement appends a comment to a source file; restore it whatever happens.
restore_source() { if [ -f "$OUT/Program.cs.bak" ]; then mv "$OUT/Program.cs.bak" "$CHANGED"; fi; }
trap restore_source EXIT

rebuild_after_change() { # name dockerfile context -> milliseconds of a cached rebuild after a source change
  cp "$CHANGED" "$OUT/Program.cs.bak"
  echo "// measurement $(date +%s)" >> "$CHANGED"
  local took; took=$(build "$1" "$2" "$3")
  restore_source
  echo "$took"
}

cold_start() { # image port path extra-docker-args... -> milliseconds until the path answers 200
  local image=$1 port=$2 path=$3; shift 3
  docker rm -f fsm-measure > /dev/null 2>&1 || true
  local start; start=$(ms)
  docker run -d --name fsm-measure -p "$port:8080" "$@" "$image" > /dev/null
  for _ in $(seq 1 1200); do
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
  # mktemp creates a private folder (0700); the optimised image runs as a non-root user, which must read the file.
  chmod 755 "$data"; chmod 644 "$data/sample-50mb.bin"
  local cold; cold=$(cold_start "$image" 18080 /health -e Admin__Token=measure-token-0123456789 \
    -e Storage__Path=/data/files -v "$data:/data/files:ro")
  sleep 5
  local idle; idle=$(memory_mib fsm-measure)
  # Load: 20 parallel downloads of a 50 MB file (NFR-05 scale), peak memory sampled while they run. Every download
  # must succeed, otherwise the memory figure would describe error responses, not transfers.
  local pids=() ok=0
  for _ in $(seq 1 20); do curl -fs -o /dev/null "http://127.0.0.1:18080/api/files/sample-50mb.bin/content" & pids+=($!); done
  local peak=0 m
  for _ in $(seq 1 10); do m=$(memory_mib fsm-measure); peak=$(awk -v a="$peak" -v b="$m" 'BEGIN { print (b > a) ? b : a }'); sleep 0.3; done
  for pid in "${pids[@]}"; do if wait "$pid"; then ok=$((ok + 1)); fi; done
  docker rm -f fsm-measure > /dev/null; rm -rf "$data"
  if [ "$ok" -ne 20 ]; then echo "only $ok of 20 downloads succeeded for $label" >&2; return 1; fi
  printf '{"label":"%s","coldStartMs":%s,"idleMemoryMiB":%s,"peakMemoryMiB":%s,"downloadsOk":%s}' \
    "$label" "$cold" "$idle" "$peak" "$ok"
}

admin_metrics() { # label image path -> JSON object (cold start until the page answers, memory when idle)
  local label=$1 image=$2 path=$3
  local cold; cold=$(cold_start "$image" 18081 "$path" -e API_UPSTREAM=127.0.0.1:9)
  sleep 3
  local idle; idle=$(memory_mib fsm-measure)
  docker rm -f fsm-measure > /dev/null
  printf '{"label":"%s","coldStartMs":%s,"idleMemoryMiB":%s}' "$label" "$cold" "$idle"
}

field() { echo "$1" | sed -E "s/.*\"$2\":([0-9.]+).*/\1/"; }
change() { awk -v a="$1" -v b="$2" 'BEGIN { if (a > 0) printf "%+.0f %%", (b - a) * 100 / a; else print "—" }'; }

echo "Building images without cache..." >&2
base_build=$(build fsm-server:baseline server/Dockerfile.baseline . --no-cache)
opt_build=$(build fsm-server:optimised server/Dockerfile . --no-cache)
admin_base_build=$(build fsm-admin:baseline admin/Dockerfile.baseline admin --no-cache)
admin_build=$(build fsm-admin:optimised admin/Dockerfile admin --no-cache)

echo "Rebuilding after a one-line code change (with cache)..." >&2
base_rebuild=$(rebuild_after_change fsm-server:baseline server/Dockerfile.baseline .)
opt_rebuild=$(rebuild_after_change fsm-server:optimised server/Dockerfile .)

base_size=$(size_of fsm-server:baseline); opt_size=$(size_of fsm-server:optimised)
admin_base_size=$(size_of fsm-admin:baseline); admin_size=$(size_of fsm-admin:optimised)

echo "Cold start and memory..." >&2
base_run=$(server_metrics baseline fsm-server:baseline)
opt_run=$(server_metrics optimised fsm-server:optimised)
admin_base_run=$(admin_metrics baseline fsm-admin:baseline /)
admin_run=$(admin_metrics optimised fsm-admin:optimised /healthz)

host="$(uname -sm)"; docker_version="$(docker version -f '{{.Server.Version}}' 2>/dev/null || echo unknown)"

cat > "$OUT/containers.json" <<JSON
{
  "measuredAt": "$(date -u +%Y-%m-%dT%H:%M:%SZ)",
  "host": "$host",
  "docker": "$docker_version",
  "server": {
    "baseline": { "buildMs": $base_build, "rebuildAfterChangeMs": $base_rebuild, "sizeBytes": $base_size, "run": $base_run },
    "optimised": { "buildMs": $opt_build, "rebuildAfterChangeMs": $opt_rebuild, "sizeBytes": $opt_size, "run": $opt_run }
  },
  "admin": {
    "baseline": { "buildMs": $admin_base_build, "sizeBytes": $admin_base_size, "run": $admin_base_run },
    "optimised": { "buildMs": $admin_build, "sizeBytes": $admin_size, "run": $admin_run }
  }
}
JSON

cat > "$OUT/containers.md" <<MD
### Container measurements ($(date -u +%Y-%m-%d), $host, Docker $docker_version)

| Metric | Server, before | Server, after | Change | Admin, before | Admin, after | Change |
|---|---|---|---|---|---|---|
| Build without cache, s | $(seconds "$base_build") | $(seconds "$opt_build") | $(change "$base_build" "$opt_build") | $(seconds "$admin_base_build") | $(seconds "$admin_build") | $(change "$admin_base_build" "$admin_build") |
| Rebuild after a one-line code change, s | $(seconds "$base_rebuild") | $(seconds "$opt_rebuild") | $(change "$base_rebuild" "$opt_rebuild") | — | — | — |
| Image size, MiB | $(mib "$base_size") | $(mib "$opt_size") | $(change "$base_size" "$opt_size") | $(mib "$admin_base_size") | $(mib "$admin_size") | $(change "$admin_base_size" "$admin_size") |
| Cold start to the first healthy response, s | $(seconds "$(field "$base_run" coldStartMs)") | $(seconds "$(field "$opt_run" coldStartMs)") | — | $(seconds "$(field "$admin_base_run" coldStartMs)") | $(seconds "$(field "$admin_run" coldStartMs)") | — |
| Memory when idle, MiB | $(field "$base_run" idleMemoryMiB) | $(field "$opt_run" idleMemoryMiB) | — | $(field "$admin_base_run" idleMemoryMiB) | $(field "$admin_run" idleMemoryMiB) | — |
| Peak memory, 20 parallel 50 MB downloads (all succeeded), MiB | $(field "$base_run" peakMemoryMiB) | $(field "$opt_run" peakMemoryMiB) | — | — | — | — |

Before: \`server/Dockerfile.baseline\`, \`admin/Dockerfile.baseline\` (single stage, full base image). After: the
images of \`docker-compose.yml\`. Size: \`docker image inspect\` (.Size).
MD

cat "$OUT/containers.md"
