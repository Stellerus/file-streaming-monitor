using Microsoft.Net.Http.Headers;

/// <summary>Public endpoints: health check, catalog and file delivery (US-1.1, US-1.2, US-2.1, US-2.2, US-2.4).</summary>
public static class FileEndpoints
{
    public static void MapFileEndpoints(this WebApplication app)
    {
        app.MapGet("/health", () => new HealthResponse("ok"));

        app.MapGet("/api/files", (FileCatalog catalog) => catalog.List());

        app.MapGet("/api/files/{name}", (string name, FileCatalog catalog) =>
        {
            if (!FileCatalog.IsValidName(name))
            {
                return Problems.InvalidFileName();
            }

            var item = catalog.Describe(name);
            return item is null ? Problems.FileNotFound(name) : Results.Ok(item);
        });

        app.MapGet("/api/files/{name}/content", GetContent);
    }

    // Range handling (NFR-11): a satisfiable single range -> 206 + Content-Range; an unsatisfiable range -> 416 with
    // "Content-Range: bytes */length"; a syntactically invalid or unsupported Range header is ignored -> 200.
    private static IResult GetContent(
        string name,
        bool? download,
        HttpContext http,
        FileCatalog catalog,
        SessionStore sessions,
        MonitoringState monitoring)
    {
        var track = monitoring.Enabled;
        var clientId = Header(http, "X-Client-Id");
        var transferId = Header(http, "X-Transfer-Id");

        if (!FileCatalog.IsValidName(name))
        {
            if (track)
            {
                sessions.RecordFailure(name, clientId, transferId, StatusCodes.Status400BadRequest, ErrorCodes.InvalidFileName);
            }

            return Problems.InvalidFileName();
        }

        var file = catalog.Find(name);
        if (file is null)
        {
            if (track)
            {
                sessions.RecordFailure(name, clientId, transferId, StatusCodes.Status404NotFound, ErrorCodes.FileNotFound);
            }

            return Problems.FileNotFound(name);
        }

        // RFC 9110 14.2: a Range header with a unit other than "bytes" must be ignored. The framework's range
        // processing does not check the unit, so such a header is removed here and the whole file is sent (200).
        IgnoreNonByteRange(http);

        // An unsatisfiable range is answered here, so that the 416 carries a Problem Details body with a code.
        // With If-Range the framework decides (the range may be ignored), so the check is skipped then.
        if (IsUnsatisfiableRange(http, file.Length))
        {
            if (track)
            {
                sessions.RecordFailure(
                    file.Name, clientId, transferId, StatusCodes.Status416RangeNotSatisfiable, ErrorCodes.RangeNotSatisfiable);
            }

            http.Response.Headers.ContentRange = $"bytes */{file.Length}";
            return Problems.RangeNotSatisfiable(file.Name, file.Length);
        }

        Stream stream = new FileStream(
            file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);

        if (track)
        {
            var session = sessions.Start(file.Name, clientId, transferId, file.Length);
            http.Response.Headers["X-Session-Id"] = session.Id.ToString();
            http.Response.OnCompleted(() =>
            {
                sessions.Finish(session, http);
                return Task.CompletedTask;
            });
            stream = new CountingStream(stream, session);
        }

        var modified = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero);
        var etag = new EntityTagHeaderValue($"\"{file.Length:x}-{file.LastWriteTimeUtc.Ticks:x}\"");

        return Results.File(
            stream,
            catalog.ContentTypeOf(file.Name),
            fileDownloadName: download == true ? file.Name : null,
            lastModified: modified,
            entityTag: etag,
            enableRangeProcessing: true);
    }

    internal static void IgnoreNonByteRange(HttpContext http)
    {
        var value = http.Request.Headers.Range.ToString().TrimStart();
        if (value.Length > 0 && !value.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            http.Request.Headers.Remove(HeaderNames.Range);
        }
    }

    /// <summary>Same rule as the framework: one byte range whose start is at or after the end of the file, or "bytes=-0".</summary>
    internal static bool IsUnsatisfiableRange(HttpContext http, long length)
    {
        if (http.Request.Headers.ContainsKey(HeaderNames.IfRange))
        {
            return false;
        }

        var range = http.Request.GetTypedHeaders().Range;
        if (range is null
            || !range.Unit.Equals("bytes", StringComparison.OrdinalIgnoreCase)
            || range.Ranges.Count != 1)
        {
            return false;
        }

        var item = range.Ranges.First();
        return item.From is long from ? from >= length : item.To is 0 || length == 0;
    }

    private static string? Header(HttpContext http, string name)
    {
        var value = http.Request.Headers[name].ToString().Trim();
        if (value.Length == 0)
        {
            return null;
        }

        return value.Length <= 64 ? value : value[..64];
    }
}
