using FileStreaming.Application.Sessions;
using FileStreaming.Domain;
using Microsoft.EntityFrameworkCore;

namespace FileStreaming.Infrastructure.Persistence;

/// <summary>Settings of the session journal (configuration section "Persistence").</summary>
public sealed class PersistenceOptions
{
    /// <summary>"sqlite" (default, durable) or "memory" (records are lost on restart). Persistence__Provider.</summary>
    public string Provider { get; set; } = "sqlite";

    /// <summary>Path of the SQLite database file (Persistence__SqlitePath).</summary>
    public string SqlitePath { get; set; } = "data/db/sessions.db";

    /// <summary>Label written into every new session (Experiment__RunLabel), for comparing experiment series.</summary>
    public string? RunLabel { get; set; }

    /// <summary>True when the SQLite journal is used.</summary>
    public bool UsesSqlite => !string.Equals(Provider, "memory", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Session journal in SQLite through Entity Framework Core. One row per session, written when the session starts
/// and updated once when it ends. A short-lived context per operation keeps the journal safe for concurrent requests.
/// </summary>
public sealed class SqliteSessionJournal(IDbContextFactory<SessionDbContext> contexts, PersistenceOptions options)
    : ISessionJournal
{
    /// <inheritdoc />
    public async Task AddAsync(TransferSession session, CancellationToken cancellationToken = default)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        db.Sessions.Add(ToRecord(session, options.RunLabel));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task SaveEndAsync(TransferSession session, CancellationToken cancellationToken = default)
    {
        var end = session.End ?? throw new InvalidOperationException($"Session {session.Id} has not ended.");
        var status = end.Status;
        var statusCode = end.StatusCode;
        var errorCode = end.ErrorCode;
        var rangeStart = end.Range?.From;
        var rangeEnd = end.Range?.To;
        var expected = end.BytesExpected;
        var sent = session.BytesSent;
        var endedAt = end.EndedAt.ToUnixTimeMilliseconds();

        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        await db.Sessions
            .Where(s => s.Id == session.Id)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(s => s.Status, status)
                    .SetProperty(s => s.StatusCode, statusCode)
                    .SetProperty(s => s.ErrorCode, errorCode)
                    .SetProperty(s => s.RangeStart, rangeStart)
                    .SetProperty(s => s.RangeEnd, rangeEnd)
                    .SetProperty(s => s.BytesExpected, expected)
                    .SetProperty(s => s.BytesSent, sent)
                    .SetProperty(s => s.EndedAtMs, endedAt),
                cancellationToken);
    }

    /// <inheritdoc />
    public async Task<TransferSession?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var record = await db.Sessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        return record is null ? null : ToSession(record);
    }

    /// <inheritdoc />
    public async Task<(IReadOnlyList<TransferSession> Items, int Total)> ListAsync(
        string? status, int skip, int take, CancellationToken cancellationToken = default)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var query = db.Sessions.AsNoTracking();
        if (status is not null)
        {
            query = query.Where(s => s.Status == status);
        }

        var total = await query.CountAsync(cancellationToken);
        var records = await query
            .OrderByDescending(s => s.StartedAtMs)
            .ThenByDescending(s => s.Id) // stable order for sessions started in the same millisecond
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (records.Select(ToSession).ToList(), total);
    }

    /// <inheritdoc />
    public async Task<SessionCounts> CountAsync(
        DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken = default)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var query = db.Sessions.AsNoTracking();
        if (from is { } f)
        {
            var fromMs = f.ToUnixTimeMilliseconds();
            query = query.Where(s => s.StartedAtMs >= fromMs);
        }

        if (to is { } t)
        {
            var toMs = t.ToUnixTimeMilliseconds();
            query = query.Where(s => s.StartedAtMs < toMs);
        }

        var byStatus = await query
            .GroupBy(s => s.Status)
            .Select(g => new { Status = g.Key, Count = g.Count(), Bytes = g.Sum(s => s.BytesSent) })
            .ToListAsync(cancellationToken);

        var errors = await query
            .Where(s => s.Status == SessionStatus.Failed && s.ErrorCode != null)
            .GroupBy(s => s.ErrorCode!)
            .Select(g => new { Code = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int Count(string state) => byStatus.Where(r => r.Status == state).Sum(r => r.Count);

        return new SessionCounts(
            byStatus.Sum(r => r.Count),
            Count(SessionStatus.Active),
            Count(SessionStatus.Completed),
            Count(SessionStatus.Interrupted),
            Count(SessionStatus.Failed),
            byStatus.Where(r => r.Status != SessionStatus.Active).Sum(r => r.Bytes),
            errors.OrderBy(e => e.Code, StringComparer.Ordinal).ToDictionary(e => e.Code, e => e.Count));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TransferSession>> ReadAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var records = await db.Sessions.AsNoTracking().OrderBy(s => s.StartedAtMs).ThenBy(s => s.Id).ToListAsync(cancellationToken);
        return records.Select(ToSession).ToList();
    }

    /// <inheritdoc />
    public async Task<int> CloseUnfinishedAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var endedAt = now.ToUnixTimeMilliseconds();
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        return await db.Sessions
            .Where(s => s.Status == SessionStatus.Active)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(s => s.Status, SessionStatus.Interrupted)
                    .SetProperty(s => s.EndedAtMs, endedAt),
                cancellationToken);
    }

    internal static SessionRecord ToRecord(TransferSession session, string? runLabel)
    {
        var end = session.End;
        return new SessionRecord
        {
            Id = session.Id,
            FileName = session.FileName,
            ClientId = session.ClientId,
            TransferId = session.TransferId,
            Status = session.Status,
            StatusCode = end?.StatusCode,
            ErrorCode = end?.ErrorCode,
            RangeStart = end?.Range?.From,
            RangeEnd = end?.Range?.To,
            BytesExpected = session.BytesExpected,
            BytesSent = session.BytesSent,
            StartedAtMs = session.StartedAt.ToUnixTimeMilliseconds(),
            EndedAtMs = end?.EndedAt.ToUnixTimeMilliseconds(),
            RunLabel = runLabel,
        };
    }

    internal static TransferSession ToSession(SessionRecord r)
    {
        TransferEnd? end = null;
        if (r.Status != SessionStatus.Active)
        {
            ByteRange? range = r.RangeStart is { } from && r.RangeEnd is { } to ? new ByteRange(from, to) : null;
            end = new TransferEnd(
                r.Status,
                r.StatusCode,
                r.ErrorCode,
                range,
                r.BytesExpected,
                DateTimeOffset.FromUnixTimeMilliseconds(r.EndedAtMs ?? r.StartedAtMs));
        }

        return TransferSession.Restore(
            r.Id,
            r.FileName,
            r.ClientId,
            r.TransferId,
            DateTimeOffset.FromUnixTimeMilliseconds(r.StartedAtMs),
            r.BytesExpected,
            r.BytesSent,
            end);
    }
}
