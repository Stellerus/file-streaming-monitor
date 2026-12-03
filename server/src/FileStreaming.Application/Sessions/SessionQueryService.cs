using FileStreaming.Application.Common;
using FileStreaming.Application.Contracts;
using FileStreaming.Application.Monitoring;
using FileStreaming.Application.Privacy;
using FileStreaming.Domain;

namespace FileStreaming.Application.Sessions;

/// <summary>
/// Read side of sessions (US-4.2): one session, a filtered page, statistics. Combines the durable journal with the
/// live byte counters of active sessions, so an active session always shows its current progress.
/// </summary>
public sealed class SessionQueryService(
    ISessionJournal journal,
    IActiveSessionRegistry active,
    MonitoringPipeline pipeline,
    IClientIdMasker masker,
    TimeProvider time)
{
    /// <summary>Page size when the client does not send "limit".</summary>
    public const int DefaultLimit = 100;

    /// <summary>Largest allowed page.</summary>
    public const int MaxLimit = 1000;

    /// <summary>One session by id.</summary>
    public async Task<Result<SessionDto>> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var session = active.Find(id) ?? await journal.FindAsync(id, cancellationToken);
        return session is null ? AppErrors.SessionNotFound(id) : SessionMapper.ToDto(session, time.GetUtcNow(), masker);
    }

    /// <summary>Sessions, newest first, with offset pagination (X-Total-Count = number of matches).</summary>
    public async Task<Result<Page<SessionDto>>> ListAsync(
        string? status, int? limit, int? offset, CancellationToken cancellationToken = default)
    {
        if (status is not null && !SessionStatus.IsKnown(status))
        {
            return AppErrors.Validation("status", "status must be one of: active, completed, interrupted, failed.");
        }

        var take = limit ?? DefaultLimit;
        if (take is < 1 or > MaxLimit)
        {
            return AppErrors.Validation("limit", $"limit must be between 1 and {MaxLimit}.");
        }

        var skip = offset ?? 0;
        if (skip < 0)
        {
            return AppErrors.Validation("offset", "offset must be 0 or greater.");
        }

        var (items, total) = await journal.ListAsync(status, skip, take, cancellationToken);
        var now = time.GetUtcNow();

        // Stored rows of active sessions are written at start; the registry has their live counters.
        var dtos = items.Select(s => SessionMapper.ToDto(active.Find(s.Id) ?? s, now, masker)).ToList();
        return new Page<SessionDto>(dtos, total);
    }

    /// <summary>Totals for sessions that started in [from, to) (US-4.3).</summary>
    public async Task<Result<StatsDto>> StatsAsync(
        DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken = default)
    {
        if (from is not null && to is not null && from >= to)
        {
            return AppErrors.Validation("from", "from must be earlier than to.");
        }

        var counts = await journal.CountAsync(from, to, cancellationToken);
        var running = active.Snapshot()
            .Where(s => (from is null || s.StartedAt >= from) && (to is null || s.StartedAt < to))
            .ToList();

        var finished = counts.Completed + counts.Interrupted + counts.Failed;
        var unbounded = from is null && to is null;

        return new StatsDto(
            time.GetUtcNow(),
            from,
            to,
            counts.Active,
            Math.Round(unbounded && pipeline.LatestSample is { } sample
                ? sample.TotalBytesPerSecond
                : running.Sum(s => s.CurrentBytesPerSecond), 1),
            counts.Total,
            counts.Completed,
            counts.Interrupted,
            counts.Failed,
            StatisticsRules.ErrorRate(counts.Failed, finished),
            counts.BytesSent + running.Sum(s => s.BytesSent),
            counts.ErrorsByType);
    }
}

/// <summary>Definitions of derived metrics, kept in one place so the API and the documentation agree.</summary>
public static class StatisticsRules
{
    /// <summary>
    /// Share of failed sessions among ended ones (active sessions are not counted; interrupted ones are not errors),
    /// rounded to four decimals. 0 when nothing has ended yet.
    /// </summary>
    public static double ErrorRate(long failed, long ended) => ended == 0 ? 0 : Math.Round((double)failed / ended, 4);
}
