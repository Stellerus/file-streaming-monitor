using FileStreaming.Application.Monitoring;
using FileStreaming.Application.Privacy;
using FileStreaming.Domain;
using Microsoft.Extensions.Logging;

namespace FileStreaming.Application.Sessions;

/// <summary>
/// Records every delivery as a transfer session (US-4.1, US-4.3): start, bytes, end. Keeps the active registry, the
/// durable journal and the real-time counters in step and writes one structured log event per start and end.
/// </summary>
public sealed partial class TransferTracker(
    IActiveSessionRegistry active,
    ISessionJournal journal,
    TransferCounters counters,
    ILiveUpdateTrigger live,
    IClientIdMasker masker,
    TimeProvider time,
    ILogger<TransferTracker> logger)
{
    /// <summary>Starts a session for a file of <paramref name="fileLength"/> bytes.</summary>
    public async Task<TransferSession> StartAsync(
        string fileName, string? clientId, string? transferId, long fileLength, CancellationToken cancellationToken = default)
    {
        var session = TransferSession.Start(Guid.NewGuid(), fileName, clientId, transferId, fileLength, time.GetUtcNow());

        // Journal first: if the database is unavailable, nothing is left half-registered.
        await journal.AddAsync(session, cancellationToken);
        active.Add(session);
        counters.SessionStarted();
        live.SessionsChanged();

        LogStarted(logger, session.Id, session.TransferId, masker.Mask(session.ClientId), session.FileName, fileLength);
        return session;
    }

    /// <summary>Counts bytes handed to the response of <paramref name="session"/>. Called for every block.</summary>
    public void AddBytes(TransferSession session, long count)
    {
        session.AddBytes(count);
        counters.AddBytes(count);
    }

    /// <summary>Records a request that was refused before any data was sent (invalid name, missing file, 416).</summary>
    public async Task<TransferSession> RejectAsync(
        string fileName,
        string? clientId,
        string? transferId,
        int statusCode,
        string errorCode,
        CancellationToken cancellationToken = default)
    {
        var session = TransferSession.Rejected(
            Guid.NewGuid(), fileName, clientId, transferId, statusCode, errorCode, time.GetUtcNow());

        await journal.AddAsync(session, cancellationToken);
        counters.SessionEnded(SessionStatus.Failed);

        LogRejected(logger, session.Id, session.TransferId, masker.Mask(session.ClientId), session.FileName, statusCode, errorCode);
        return session;
    }

    /// <summary>Ends a session with the outcome of its HTTP response.</summary>
    public async Task FinishAsync(TransferSession session, TransferOutcome outcome, CancellationToken cancellationToken = default)
    {
        var end = session.Finish(outcome, time.GetUtcNow());
        counters.SessionEnded(end.Status);

        try
        {
            // Journal before the registry, so the session is always found by id in one of them.
            await journal.SaveEndAsync(session, cancellationToken);
        }
        finally
        {
            active.Remove(session.Id);
            live.SessionsChanged();
        }

        LogEnded(
            logger,
            session.Id,
            session.TransferId,
            masker.Mask(session.ClientId),
            session.FileName,
            end.Status,
            end.StatusCode,
            end.ErrorCode,
            session.BytesSent,
            (long)session.Duration(end.EndedAt).TotalMilliseconds);
    }

    [LoggerMessage(EventId = 1001, Level = LogLevel.Information,
        Message = "Transfer {SessionId} started (transfer {TransferId}, client {ClientId}): {FileName}, {FileLength} bytes")]
    private static partial void LogStarted(
        ILogger logger, Guid sessionId, string? transferId, string? clientId, string fileName, long fileLength);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Information,
        Message = "Transfer {SessionId} (transfer {TransferId}, client {ClientId}) {FileName} ended {Status}: status {StatusCode}, error {ErrorCode}, {BytesSent} bytes in {DurationMs} ms")]
    private static partial void LogEnded(
        ILogger logger,
        Guid sessionId,
        string? transferId,
        string? clientId,
        string fileName,
        string status,
        int? statusCode,
        string? errorCode,
        long bytesSent,
        long durationMs);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Warning,
        Message = "Transfer {SessionId} (transfer {TransferId}, client {ClientId}) refused: {FileName} -> {StatusCode} {ErrorCode}")]
    private static partial void LogRejected(
        ILogger logger, Guid sessionId, string? transferId, string? clientId, string fileName, int statusCode, string errorCode);
}
