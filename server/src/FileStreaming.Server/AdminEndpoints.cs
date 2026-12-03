using System.Globalization;
using FileStreaming.Application.Export;
using FileStreaming.Application.Monitoring;
using FileStreaming.Application.Sessions;

/// <summary>Administrator and researcher endpoints, all behind the admin token (US-4.1–4.3, US-5.2, US-5.3, US-6.5).</summary>
public static class AdminEndpoints
{
    private static readonly byte[] EventPrefix = "event: snapshot\ndata: "u8.ToArray();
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

    // Server-Sent Events: the current snapshot right away, then one per second (NFR-06).
    private static async Task StreamAsync(HttpContext http, ISnapshotFeed feed, MonitoringPipeline pipeline)
    {
        var cancel = http.RequestAborted;
        http.Response.Headers.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache";
        http.Response.Headers["X-Accel-Buffering"] = "no"; // tells nginx not to buffer the stream

        using var subscription = feed.Subscribe();
        try
        {
            await WriteFrameAsync(http, pipeline.CurrentFrame(), cancel);
            await foreach (var frame in subscription.ReadAllAsync(cancel))
            {
                await WriteFrameAsync(http, frame, cancel);
            }
        }
        catch (OperationCanceledException)
        {
            // The client disconnected.
        }
    }

    private static async Task WriteFrameAsync(HttpContext http, SnapshotFrame frame, CancellationToken cancel)
    {
        // The JSON was serialised once for all subscribers; each stream only copies bytes.
        var body = http.Response.Body;
        await body.WriteAsync(EventPrefix, cancel);
        await body.WriteAsync(frame.Json, cancel);
        await body.WriteAsync(EventSuffix, cancel);
        await body.FlushAsync(cancel);
    }
}
