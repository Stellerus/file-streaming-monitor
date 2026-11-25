# Tutorial 1: a download that survives network drops

**Goal:** integrate a client that downloads a large file, can be paused, and continues from the last
received byte after a pause or a network drop instead of starting again (user story US-2.4).

**You need:** the server running ([Getting Started](../getting-started.md)) and a file of a few hundred MB
in `data/files/`, here `archive.zip`.

## How it works

```mermaid
sequenceDiagram
    participant C as Client
    participant S as Server
    C->>S: GET /api/files/archive.zip/content<br/>X-Transfer-Id: dl-1
    S-->>C: 200, Content-Length: 300000000, ETag: "abc"
    Note over C: connection drops after 120 000 000 bytes
    C->>S: GET …/content, Range: bytes=120000000-<br/>If-Range: "abc", X-Transfer-Id: dl-1
    S-->>C: 206, Content-Range: bytes 120000000-299999999/300000000
    Note over C: append to the partial file → complete
```

The server never keeps state for the client: the client stores how many bytes it has and the `ETag`,
and asks for the rest.

## Step 1. Find the file and its size

```bash
curl http://localhost:8080/api/files/archive.zip
```

```json
{"name":"archive.zip","sizeBytes":300000000,"contentType":"application/zip","modifiedAt":"2026-11-20T09:30:00+00:00"}
```

Keep `sizeBytes`: it lets you show progress and check the final length.

## Step 2. Start the download and remember the ETag

Choose a transfer id for this download (any string up to 64 characters) and send it on **every** request
of this download, so the administrator sees the first request and the resumes as one transfer.

```bash
curl -D headers.txt -o archive.zip.part \
     -H "X-Transfer-Id: dl-1" -H "X-Client-Id: tutorial" \
     http://localhost:8080/api/files/archive.zip/content
```

Stop it with **Ctrl+C** after a few seconds to simulate a network drop. `headers.txt` now contains:

```http
HTTP/1.1 200 OK
Content-Length: 300000000
Accept-Ranges: bytes
ETag: "11e1a300-8dd0a1b2c3d4e5f"
X-Session-Id: 9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d
```

`Accept-Ranges: bytes` confirms that resuming is possible. Save the `ETag` value.

## Step 3. Resume from the last byte

The number of bytes already received is the size of the partial file:

```bash
# Linux/macOS
OFFSET=$(stat -c %s archive.zip.part)      # macOS: stat -f %z archive.zip.part
# Windows PowerShell
$OFFSET = (Get-Item archive.zip.part).Length
```

Ask for the rest and append it:

```bash
curl -i -H "Range: bytes=$OFFSET-" \
     -H 'If-Range: "11e1a300-8dd0a1b2c3d4e5f"' \
     -H "X-Transfer-Id: dl-1" -H "X-Client-Id: tutorial" \
     http://localhost:8080/api/files/archive.zip/content >> archive.zip.part
```

(`curl -C - -o archive.zip.part URL` does the same offset calculation for you.)

## Step 4. Interpret the answer

| Status | Meaning | Client action |
|---|---|---|
| `206 Partial Content` | `Content-Range: bytes <offset>-<last>/<total>`; the body is the rest of the file | Append the body; done when the file length equals `total` |
| `200 OK` | The file has changed since your `ETag` (or the server ignored the range) | Throw the partial file away and write this body from the start |
| `416 Range Not Satisfiable` | `offset` ≥ file length; `Content-Range: bytes */<total>` | If your file length equals `total`, the download is already complete; otherwise restart from 0 |
| `404` `file_not_found` | The file was removed | Show an error; refresh the catalog |

Always check the status code, never only the body: appending a `200` body to a partial file corrupts it.

## Step 5. The same in Kotlin (Android client)

```kotlin
// OkHttp; runs on a background dispatcher.
suspend fun resume(client: OkHttpClient, baseUrl: String, name: String, target: File, etag: String?, transferId: String) {
    val offset = if (target.exists()) target.length() else 0L
    val request = Request.Builder()
        .url("$baseUrl/api/files/${Uri.encode(name)}/content")
        .header("X-Transfer-Id", transferId)
        .apply {
            if (offset > 0) header("Range", "bytes=$offset-")
            if (offset > 0 && etag != null) header("If-Range", etag)
        }
        .build()

    client.newCall(request).execute().use { response ->
        when (response.code) {
            206 -> FileOutputStream(target, /* append = */ true).use { response.body!!.byteStream().copyTo(it) }
            200 -> FileOutputStream(target, /* append = */ false).use { response.body!!.byteStream().copyTo(it) }
            416 -> return // already complete if target.length() == total from Content-Range
            else -> throw ApiException.fromProblem(response) // parse application/problem+json, switch on "code"
        }
    }
}
```

When the connection drops, `copyTo` throws an `IOException`; the bytes already written stay in `target`,
so the next call continues from there. Retry with a growing delay (1 s, 2 s, 4 s, …) once the network is back.

## Step 6. Check what the server recorded

```bash
curl -H "Authorization: Bearer $ADMIN_TOKEN" "http://localhost:8080/api/admin/sessions?limit=2"
```

You will see two sessions with `transferId: "dl-1"`: the first one `interrupted` (`bytesSent` < `bytesExpected`)
and the second one `completed`, with `rangeStart` equal to your offset. `interrupted` is not an error: pauses,
cancels and drops all look the same to the server.

The whole tutorial is also a script: [`examples/resume-download.sh`](../../examples/resume-download.sh).

## What you have learned

* `Accept-Ranges: bytes` + `Range: bytes=<offset>-` resume a download from the last byte.
* `If-Range` with the `ETag` protects against appending a newer version of the file to an old part.
* `206`, `200` and `416` each need a different client action.
* `X-Transfer-Id` groups the requests of one download in the statistics.
