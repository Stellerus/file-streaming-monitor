using FileStreaming.Application.Files;
using FileStreaming.Application.Monitoring;
using FileStreaming.Application.Sessions;
using Microsoft.Net.Http.Headers;

/// <summary>Response of GET /health.</summary>
public sealed record HealthResponse(string Status);

/// <summary>Public endpoints: health check, catalog and file delivery (US-1.1, US-1.2, US-2.1, US-2.2, US-2.4).</summary>
public static class FileEndpoints
{
    private const int MaxHeaderLength = 64;

    /// <summary>Maps /health and /api/files.</summary>
    public static void MapFileEndpoints(this WebApplication app)
    {
        app.MapGet("/health", () => new HealthResponse("ok"));

        app.MapGet("/api/files", (CatalogService catalog) => catalog.List());

        app.MapGet("/api/files/{name}", (string name, CatalogService catalog) =>
        {
            var result = catalog.Describe(name);
            return result.IsSuccess ? Results.Ok(result.Value) : Problems.For(result.Error!);
        });

        app.MapGet("/api/files/{name}/content", GetContentAsync);
    }

    // Range handling (NFR-11): a satisfiable single range -> 206 + Content-Range; an unsatisfiable range -> 416 with
    // "Content-Range: bytes */length"; a syntactically invalid or unsupported Range header is ignored -> 200.
    private static async Task<IResult> GetContentAsync(
        string name,
        bool? download,
        HttpContext http,
        CatalogService catalog,
        TransferTracker tracker,
        MonitoringSwitch monitoring)
    {
        var track = monitoring.Enabled;
        var clientId = Header(http, "X-Client-Id");
        var transferId = Header(http, "X-Transfer-Id");

        var resolved = catalog.Resolve(name);
        if (!resolved.IsSuccess)
        {
            return await RefuseAsync(resolved.Error!, name);
        }

        var file = resolved.Value;

        // RFC 9110 14.2: a Range header with a unit other than "bytes" must be ignored. The framework's range
        // processing does not check the unit, so such a header is removed here and the whole file is sent (200).
        IgnoreNonByteRange(http);

        // An unsatisfiable range is answered here, so that the 416 carries a Problem Details body with a code.
        // With If-Range the framework decides (the range may be ignored), so the check is skipped then.
        if (IsUnsatisfiableRange(http, file.Length))
        {
            http.Response.Headers.ContentRange = $"bytes */{file.Length}";
            return await RefuseAsync(AppErrors.RangeNotSatisfiable(file.Name, file.Length), file.Name);
        }

        Stream stream = catalog.Open(file);

        if (track)
        {
            TransferSession session;
            try
            {
                session = await tracker.StartAsync(file.Name, clientId, transferId, file.Length, http.RequestAborted);
            }
            catch
            {
                await stream.DisposeAsync();
                throw;
            }

            http.Response.Headers["X-Session-Id"] = session.Id.ToString();
            http.Response.OnCompleted(() => tracker.FinishAsync(session, OutcomeOf(http), CancellationToken.None));
            stream = new CountingStream(stream, count => tracker.AddBytes(session, count));
        }

        return Results.File(
            stream,
            file.ContentType,
            fileDownloadName: download == true ? file.Name : null,
            lastModified: file.ModifiedAt,
            entityTag: new EntityTagHeaderValue(file.EntityTag),
            enableRangeProcessing: true);

        async Task<IResult> RefuseAsync(AppError error, string fileName)
        {
            if (track)
            {
                await tracker.RejectAsync(fileName, clientId, transferId, Problems.StatusOf(error), error.Code, http.RequestAborted);
            }

            return Problems.For(error);
        }
    }

    /// <summary>What the response looked like when it finished; the session decides its final state from this.</summary>
    internal static TransferOutcome OutcomeOf(HttpContext http)
    {
        var response = http.Response;
        ByteRange? range = null;
        if (ContentRangeHeaderValue.TryParse(response.Headers.ContentRange.ToString(), out var contentRange)
            && contentRange.HasRange
            && contentRange.From is { } from
            && contentRange.To is { } to)
        {
            range = new ByteRange(from, to);
        }

        return new TransferOutcome(response.StatusCode, response.ContentLength, range, http.RequestAborted.IsCancellationRequested);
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
        return item.From is long start ? start >= length : item.To is 0 || length == 0;
    }

    private static string? Header(HttpContext http, string name)
    {
        var value = http.Request.Headers[name].ToString().Trim();
        if (value.Length == 0)
        {
            return null;
        }

        return value.Length <= MaxHeaderLength ? value : value[..MaxHeaderLength];
    }
}
