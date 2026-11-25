using System.Collections.Concurrent;
using Microsoft.Net.Http.Headers;

/// <summary>
/// In-memory store of transfer sessions (US-4.1, US-4.2, US-4.3). Sessions live until the server restarts;
/// they are exported with GET /api/admin/export/sessions.
/// </summary>
public sealed class SessionStore
{
    private readonly ConcurrentDictionary<Guid, TransferSession> _sessions = new();

    public TransferSession Start(string fileName, string? clientId, string? transferId, long fileLength)
    {
        var session = new TransferSession
        {
            Id = Guid.NewGuid(),
            FileName = fileName,
            ClientId = clientId,
            TransferId = transferId,
            StartedAt = DateTimeOffset.UtcNow,
            BytesExpected = fileLength,
        };
        _sessions[session.Id] = session;
        return session;
    }

    /// <summary>Records a request that failed before any data was sent (invalid name, missing file).</summary>
    public TransferSession RecordFailure(string fileName, string? clientId, string? transferId, int statusCode, string errorCode)
    {
        var now = DateTimeOffset.UtcNow;
        var session = new TransferSession
        {
            Id = Guid.NewGuid(),
            FileName = fileName.Length <= 255 ? fileName : fileName[..255],
            ClientId = clientId,
            TransferId = transferId,
            StartedAt = now,
            EndedAt = now,
            Status = SessionStatus.Failed,
            StatusCode = statusCode,
            ErrorCode = errorCode,
        };
        _sessions[session.Id] = session;
        return session;
    }

    /// <summary>Called when the response has finished, normally or because the client went away.</summary>
    public void Finish(TransferSession session, HttpContext http)
    {
        var response = http.Response;
        session.StatusCode = response.StatusCode;
        session.BytesExpected = response.ContentLength ?? session.BytesExpected;

        if (ContentRangeHeaderValue.TryParse(response.Headers.ContentRange.ToString(), out var range) && range.HasRange)
        {
            session.RangeStart = range.From;
            session.RangeEnd = range.To;
        }

        if (response.StatusCode == StatusCodes.Status416RangeNotSatisfiable)
        {
            session.BytesExpected = 0;
            session.Status = SessionStatus.Failed;
            session.ErrorCode = ErrorCodes.RangeNotSatisfiable;
        }
        else if (response.StatusCode >= 500)
        {
            session.Status = SessionStatus.Failed;
            session.ErrorCode = ErrorCodes.ServerError;
        }
        else if (http.RequestAborted.IsCancellationRequested || session.BytesSent < session.BytesExpected)
        {
            // Pause, cancel and network loss all look the same to the server: the client stopped reading.
            session.Status = SessionStatus.Interrupted;
        }
        else
        {
            session.Status = SessionStatus.Completed;
        }

        session.CurrentBytesPerSecond = 0;
        session.EndedAt = DateTimeOffset.UtcNow;
    }

    public TransferSession? Get(Guid id) => _sessions.TryGetValue(id, out var session) ? session : null;

    public IEnumerable<TransferSession> All() => _sessions.Values;

    public void SampleSpeeds(double elapsedSeconds)
    {
        if (elapsedSeconds <= 0)
        {
            return;
        }

        foreach (var session in _sessions.Values)
        {
            if (session.Status != SessionStatus.Active)
            {
                continue;
            }

            var bytes = session.BytesSent;
            session.CurrentBytesPerSecond = (bytes - session.LastSampleBytes) / elapsedSeconds;
            session.LastSampleBytes = bytes;
        }
    }

    public MonitoringSnapshot Snapshot()
    {
        var now = DateTimeOffset.UtcNow;
        var active = _sessions.Values
            .Where(s => s.Status == SessionStatus.Active)
            .OrderBy(s => s.StartedAt)
            .Select(s => s.ToDto(now))
            .ToList();

        return new MonitoringSnapshot(now, active.Count, Math.Round(active.Sum(s => s.CurrentBytesPerSecond), 1), active);
    }

    public StatsDto Stats(DateTimeOffset? from, DateTimeOffset? to)
    {
        var now = DateTimeOffset.UtcNow;
        var inPeriod = _sessions.Values
            .Where(s => (from is null || s.StartedAt >= from) && (to is null || s.StartedAt < to))
            .ToList();

        var active = inPeriod.Where(s => s.Status == SessionStatus.Active).ToList();
        var finished = inPeriod.Count - active.Count;
        var failed = inPeriod.Count(s => s.Status == SessionStatus.Failed);

        var errorsByType = inPeriod
            .Where(s => s.Status == SessionStatus.Failed && s.ErrorCode is not null)
            .GroupBy(s => s.ErrorCode!)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count());

        return new StatsDto(
            now,
            from,
            to,
            active.Count,
            Math.Round(active.Sum(s => s.CurrentBytesPerSecond), 1),
            inPeriod.Count,
            inPeriod.Count(s => s.Status == SessionStatus.Completed),
            inPeriod.Count(s => s.Status == SessionStatus.Interrupted),
            failed,
            finished == 0 ? 0 : Math.Round((double)failed / finished, 4),
            inPeriod.Sum(s => s.BytesSent),
            errorsByType);
    }
}
