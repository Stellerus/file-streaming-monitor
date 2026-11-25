#!/usr/bin/env bash
# Tutorial 1 as a script: start a download, interrupt it after 3 s, resume it with Range + If-Range,
# and check that the result has exactly the size from the catalog.
# Usage: bash resume-download.sh <file name>    (BASE_URL defaults to http://localhost:8080)
set -euo pipefail

BASE_URL="${BASE_URL:-http://localhost:8080}"
NAME="${1:?usage: resume-download.sh <file name from GET /api/files>}"
PART="$NAME.part"
TRANSFER_ID="script-$(date +%s)"
URL="$BASE_URL/api/files/$(printf '%s' "$NAME" | sed 's/ /%20/g')/content"

size=$(curl -sf "$BASE_URL/api/files/$(printf '%s' "$NAME" | sed 's/ /%20/g')" | sed -E 's/.*"sizeBytes":([0-9]+).*/\1/')
echo "File size from the catalog: $size bytes"

rm -f "$PART" headers.txt
echo "1) Start the download and stop it after 3 s (simulated network drop)"
curl -s -D headers.txt -o "$PART" -H "X-Transfer-Id: $TRANSFER_ID" --max-time 3 --limit-rate 2M "$URL" || true
etag=$(grep -i '^etag:' headers.txt | cut -d' ' -f2- | tr -d '\r')
offset=$(stat -c %s "$PART" 2>/dev/null || stat -f %z "$PART")
echo "   received $offset bytes, ETag $etag"

echo "2) Resume from byte $offset"
status=$(curl -s -o resume.bin -w '%{http_code}' -H "Range: bytes=$offset-" -H "If-Range: $etag" -H "X-Transfer-Id: $TRANSFER_ID" "$URL")
case "$status" in
  206) cat resume.bin >> "$PART"; echo "   206 Partial Content: appended" ;;
  200) mv resume.bin "$PART"; echo "   200 OK: the file changed on the server, replaced the partial file" ;;
  416) echo "   416: the partial file was already complete" ;;
  *)   echo "   unexpected status $status"; cat resume.bin; exit 1 ;;
esac
rm -f resume.bin headers.txt

final=$(stat -c %s "$PART" 2>/dev/null || stat -f %z "$PART")
if [ "$final" = "$size" ]; then mv "$PART" "$NAME"; echo "OK: $NAME has $final bytes"; else echo "Size mismatch: $final != $size"; exit 1; fi
