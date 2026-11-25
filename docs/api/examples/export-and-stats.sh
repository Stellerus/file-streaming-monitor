#!/usr/bin/env bash
# Tutorial 2 as a script: statistics for the last hour, paging through sessions with X-Total-Count, CSV export.
# Usage: ADMIN_TOKEN=... bash export-and-stats.sh
set -euo pipefail

BASE_URL="${BASE_URL:-http://localhost:8080}"
: "${ADMIN_TOKEN:?set ADMIN_TOKEN (see docs/api/guides/authentication.md)}"
AUTH="Authorization: Bearer $ADMIN_TOKEN"

from=$(date -u -d '1 hour ago' +%Y-%m-%dT%H:%M:%SZ 2>/dev/null || date -u -v-1H +%Y-%m-%dT%H:%M:%SZ)
echo "Statistics since $from:"
curl -sf -H "$AUTH" "$BASE_URL/api/admin/stats?from=$from"; echo

echo "Paging through sessions (limit 50):"
offset=0
while :; do
  total=$(curl -sf -D - -o /dev/null -H "$AUTH" "$BASE_URL/api/admin/sessions?limit=50&offset=$offset" | grep -i '^x-total-count:' | tr -dc '0-9')
  echo "  page at offset $offset of $total"
  offset=$((offset + 50))
  [ "$offset" -ge "$total" ] && break
done

curl -sf -OJ -H "$AUTH" "$BASE_URL/api/admin/export/sessions?format=csv"
echo "Exported: $(ls -t sessions-*.csv | head -1)"
