using System.Globalization;
using System.Text;
using FileStreaming.Application.Export;
using FileStreaming.Application.Monitoring;
using FileStreaming.Application.Sessions;

/// <summary>Administrator and researcher endpoints, all behind the admin token (US-4.1–4.3, US-5.2, US-5.3, US-6.5).</summary>
public static class AdminEndpoints
{
    // After a lost connection the browser waits this long before it reconnects (EventSource "retry" field).
    private const int ReconnectDelayMs = 2000;

    private static readonly byte[] StreamPreamble = Encoding.UTF8.GetBytes($"retry: {ReconnectDelayMs}\n\n");
    private static readonly byte[] EventSuffix = "\n\n"u8.ToArray();

    /// <summary>Maps /api/admin/*.</summary>
    public static void MapAdminEndpoints(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin")
            .AddEndpointFilter<AdminTokenFilter>()
            .RequireRateLimiting(RateLimits.AdminPolicy);

        // Offset pagination: newest first; X-Total-Count is the number of sessions matching the filter.
        admin.MapGet("/sessions", async (
            string? status, int? limit, int? offset, SessionQueryService sessions, HttpResponse response, CancellationToken cancel) =>
        {
            var result = await sessions.ListAsync(status, limit, offset, cancel);
            if (!result.IsSuccess)
            {
                return Problems.For(result.Error!);
            }

            response.Headers["X-Total-Count"] = result.Value.Total.ToString(CultureInfo.InvariantCulture);
            return Results.Ok(result.Value.Items);
        });

        admin.MapGet("/sessions/{id:guid}", async (Guid id, SessionQueryService sessions, CancellationToken cancel) =>
        {
            var result = await sessions.GetAsync(id, cancel);
            return result.IsSuccess ? Results.Ok(result.Value) : Problems.For(result.Error!);
        });

        admin.MapGet("/stats", async (DateTimeOffset? from, DateTimeOffset? to, SessionQueryService sessions, CancellationToken cancel) =>
        {
            var result = await sessions.StatsAsync(from, to, cancel);
            return result.IsSuccess ? Results.Ok(result.Value) : Problems.For(result.Error!);
        });

        admin.MapGet("/monitoring", (MonitoringSwitch monitoring) => new MonitoringSettings(monitoring.Enabled));

        admin.MapPut("/monitoring", (MonitoringSettingsUpdate body, MonitoringSwitch monitoring) =>
        {
            if (body.Enabled is null)
            {
                return Problems.Validation("enabled", "enabled is required and must be true or false.");
            }

            monitoring.Enabled = body.Enabled.Value;
            return Results.Ok(new MonitoringSettings(monitoring.Enabled));
        });

        admin.MapGet("/monitoring/stream", StreamAsync);

        // The current snapshot without opening a stream (the same JSON as the latest stream event).
        admin.MapGet("/monitoring/snapshot", (MonitoringPipeline pipeline) =>
            Results.Bytes(pipeline.CurrentFrame().Json.ToArray(), "application/json"));

        admin.MapGet("/export/sessions", async (string? format, ExportService export, CancellationToken cancel) =>
        {
            var result = await export.ExportAsync(format, cancel);
            if (!result.IsSuccess)
            {
                return Problems.For(result.Error!);
            }

            var file = result.Value;
            return Results.File(file.Content, file.ContentType, file.FileName);
        });
    }

    // Server-Sent Events: the reconnect delay, the current snapshot right away, then one per second (NFR-06).
    // Every snapshot is complete, so a client that reconnects needs no replay: Last-Event-ID is not needed and the
    // first event after a reconnect is simply the latest snapshot.
    private static async Task StreamAsync(
        HttpContext http, ISnapshotFeed feed, MonitoringPipeline pipeline, IHostApplicationLifetime lifetime)
    {
        // The stream never ends by itself: it stops when the client goes away or when the server is stopping, so a
        // restart is not held up by open dashboards (they reconnect to the new instance).
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted, lifetime.ApplicationStopping);
        var cancel = stop.Token;
        http.Response.Headers.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache";
        http.Response.Headers["X-Accel-Buffering"] = "no"; // tells nginx not to buffer the stream

        using var subscription = feed.Subscribe();
        try
        {
            await http.Response.Body.WriteAsync(StreamPreamble, cancel);
            var first = pipeline.CurrentFrame();
            await WriteFrameAsync(http, first, cancel);
            await foreach (var frame in subscription.ReadAllAsync(cancel))
            {
                // The subscription opened before the first frame was taken, so it may repeat that frame.
                if (frame.Sequence > first.Sequence)
                {
                    await WriteFrameAsync(http, frame, cancel);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The client disconnected or the server is stopping.
        }
    }

    private static async Task WriteFrameAsync(HttpContext http, SnapshotFrame frame, CancellationToken cancel)
    {
        // The JSON was serialised once for all subscribers; each stream only copies bytes. The sequence number is
        // the event id, so a client can see whether it missed snapshots (a slow client only gets the newest ones).
        var body = http.Response.Body;
        await body.WriteAsync(Encoding.ASCII.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"id: {frame.Sequence}\nevent: snapshot\ndata: ")), cancel);
        await body.WriteAsync(frame.Json, cancel);
        await body.WriteAsync(EventSuffix, cancel);
        await body.FlushAsync(cancel);
    }
}
