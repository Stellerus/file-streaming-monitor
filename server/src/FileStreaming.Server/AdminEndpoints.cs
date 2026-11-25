using System.Text;
using System.Text.Json;

/// <summary>Administrator and researcher endpoints, all behind the admin token (US-4.1–4.3, US-5.2, US-5.3, US-6.5).</summary>
public static class AdminEndpoints
{
    public const int DefaultLimit = 100;
    public const int MaxLimit = 1000;

    public static void MapAdminEndpoints(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin")
            .AddEndpointFilter<AdminTokenFilter>()
            .RequireRateLimiting(RateLimits.AdminPolicy);

        // Offset pagination: newest first; X-Total-Count is the number of sessions matching the filter.
        admin.MapGet("/sessions", (string? status, int? limit, int? offset, SessionStore sessions, HttpResponse response) =>
        {
            if (status is not null && !SessionStatus.All.Contains(status))
            {
                return Problems.Validation("status", "status must be one of: active, completed, interrupted, failed.");
            }

            var take = limit ?? DefaultLimit;
            if (take is < 1 or > MaxLimit)
            {
                return Problems.Validation("limit", $"limit must be between 1 and {MaxLimit}.");
            }

            var skip = offset ?? 0;
            if (skip < 0)
            {
                return Problems.Validation("offset", "offset must be 0 or greater.");
            }

            var now = DateTimeOffset.UtcNow;
            var matching = sessions.All()
                .Where(s => status is null || s.Status == status)
                .OrderByDescending(s => s.StartedAt)
                .ToList();
            response.Headers["X-Total-Count"] = matching.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);

            var result = matching.Skip(skip).Take(take).Select(s => s.ToDto(now)).ToList();
            return Results.Ok(result);
        });

        admin.MapGet("/sessions/{id:guid}", (Guid id, SessionStore sessions) =>
        {
            var session = sessions.Get(id);
            return session is null ? Problems.SessionNotFound(id) : Results.Ok(session.ToDto(DateTimeOffset.UtcNow));
        });

        admin.MapGet("/stats", (DateTimeOffset? from, DateTimeOffset? to, SessionStore sessions) =>
        {
            if (from is not null && to is not null && from >= to)
            {
                return Problems.Validation("from", "from must be earlier than to.");
            }

            return Results.Ok(sessions.Stats(from, to));
        });

        admin.MapGet("/monitoring", (MonitoringState monitoring) => new MonitoringSettings(monitoring.Enabled));

        admin.MapPut("/monitoring", (MonitoringSettingsUpdate body, MonitoringState monitoring) =>
        {
            if (body.Enabled is null)
            {
                return Problems.Validation("enabled", "enabled is required and must be true or false.");
            }

            monitoring.Enabled = body.Enabled.Value;
            return Results.Ok(new MonitoringSettings(monitoring.Enabled));
        });

        admin.MapGet("/monitoring/stream", StreamAsync);

        admin.MapGet("/export/sessions", (string? format, SessionStore sessions) =>
        {
            var now = DateTimeOffset.UtcNow;
            var rows = sessions.All().OrderBy(s => s.StartedAt).Select(s => s.ToDto(now)).ToList();
            var stamp = now.ToString("yyyyMMdd-HHmmss");

            return (format ?? "csv").ToLowerInvariant() switch
            {
                "csv" => Results.File(Encoding.UTF8.GetBytes(SessionCsv.Write(rows)), "text/csv", $"sessions-{stamp}.csv"),
                "json" => Results.File(
                    JsonSerializer.SerializeToUtf8Bytes(rows, JsonDefaults.Options), "application/json", $"sessions-{stamp}.json"),
                _ => Problems.Validation("format", "format must be 'csv' or 'json'."),
            };
        });
    }

    // Server-Sent Events: one "snapshot" event right away, then one per second (NFR-06).
    private static async Task StreamAsync(HttpContext http, LiveFeed feed, SessionStore sessions)
    {
        var cancel = http.RequestAborted;
        http.Response.Headers.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache";
        http.Response.Headers["X-Accel-Buffering"] = "no";

        var (id, reader) = feed.Subscribe();
        try
        {
            await WriteSnapshotAsync(http, sessions.Snapshot(), cancel);
            await foreach (var snapshot in reader.ReadAllAsync(cancel))
            {
                await WriteSnapshotAsync(http, snapshot, cancel);
            }
        }
        catch (OperationCanceledException)
        {
            // Client disconnected.
        }
        finally
        {
            feed.Unsubscribe(id);
        }
    }

    private static async Task WriteSnapshotAsync(HttpContext http, MonitoringSnapshot snapshot, CancellationToken cancel)
    {
        var json = JsonSerializer.Serialize(snapshot, JsonDefaults.Options);
        await http.Response.WriteAsync($"event: snapshot\ndata: {json}\n\n", cancel);
        await http.Response.Body.FlushAsync(cancel);
    }
}
