namespace FileStreaming.Domain;

/// <summary>
/// One HTTP delivery of a file: a whole file or one byte range (US-4.1, US-4.2). A session is a small state machine:
/// it starts as <see cref="SessionStatus.Active"/> and ends exactly once as completed, interrupted or failed.
/// </summary>
/// <remarks>
/// Thread safety: bytes are added by the request that streams the file, the speed is sampled by the 1-second
/// monitoring timer and the end state is set when the response finishes. Bytes use an atomic counter, and the end
/// state is one immutable record set with a compare-and-swap, so a reader never sees a half-finished session
/// (for example "completed" without an end time).
/// </remarks>
public sealed class TransferSession
{
    private readonly long _bytesExpectedAtStart;
    private long _bytesSent;
    private long _lastSampleBytes;
    private TransferEnd? _end;

    private TransferSession(
        Guid id, string fileName, string? clientId, string? transferId, DateTimeOffset startedAt, long bytesExpected)
    {
        Id = id;
        FileName = FileNameRules.ForRecord(fileName);
        ClientId = clientId;
        TransferId = transferId;
        StartedAt = startedAt;
        _bytesExpectedAtStart = bytesExpected;
    }

    /// <summary>Session id, sent to the client in the X-Session-Id header.</summary>
    public Guid Id { get; }

    /// <summary>Requested file name.</summary>
    public string FileName { get; }

    /// <summary>X-Client-Id of the request (installation id, only with consent), or null.</summary>
    public string? ClientId { get; }

    /// <summary>X-Transfer-Id of the request (one logical download, the "support code"), or null.</summary>
    public string? TransferId { get; }

    /// <summary>When the request arrived.</summary>
    public DateTimeOffset StartedAt { get; }

    /// <summary>Final state, or null while the session is active.</summary>
    public TransferEnd? End => Volatile.Read(ref _end);

    /// <summary>Current state, one of <see cref="SessionStatus"/>.</summary>
    public string Status => End?.Status ?? SessionStatus.Active;

    /// <summary>True until the session has ended.</summary>
    public bool IsActive => End is null;

    /// <summary>Bytes read from the file and handed to the response.</summary>
    public long BytesSent => Interlocked.Read(ref _bytesSent);

    /// <summary>Bytes the response is meant to carry: the file length at start, the response length at the end.</summary>
    public long BytesExpected => End?.BytesExpected ?? _bytesExpectedAtStart;

    /// <summary>Speed over the last sampling interval (about one second); 0 once the session has ended.</summary>
    public double CurrentBytesPerSecond { get; private set; }

    /// <summary>Starts an active session for a file of <paramref name="fileLength"/> bytes.</summary>
    public static TransferSession Start(
        Guid id, string fileName, string? clientId, string? transferId, long fileLength, DateTimeOffset now) =>
        new(id, fileName, clientId, transferId, now, fileLength);

    /// <summary>
    /// Records a request that was refused before any data was sent (invalid name, missing file, unsatisfiable range).
    /// The session is failed from the start.
    /// </summary>
    public static TransferSession Rejected(
        Guid id, string fileName, string? clientId, string? transferId, int statusCode, string errorCode, DateTimeOffset now)
    {
        var session = new TransferSession(id, fileName, clientId, transferId, now, 0);
        session._end = new TransferEnd(SessionStatus.Failed, statusCode, errorCode, null, 0, now);
        return session;
    }

    /// <summary>Rebuilds a session from a stored record (session journal).</summary>
    public static TransferSession Restore(
        Guid id,
        string fileName,
        string? clientId,
        string? transferId,
        DateTimeOffset startedAt,
        long bytesExpected,
        long bytesSent,
        TransferEnd? end)
    {
        var session = new TransferSession(id, fileName, clientId, transferId, startedAt, bytesExpected)
        {
            _bytesSent = bytesSent,
            _lastSampleBytes = bytesSent,
            _end = end,
        };
        return session;
    }

    /// <summary>Adds bytes that were handed to the response. Called for every block read from the file.</summary>
    public void AddBytes(long count)
    {
        if (count > 0)
        {
            Interlocked.Add(ref _bytesSent, count);
        }
    }

    /// <summary>
    /// Updates <see cref="CurrentBytesPerSecond"/> from the bytes sent since the previous sample. Called only by the
    /// monitoring timer.
    /// </summary>
    /// <returns>The new current speed in bytes per second.</returns>
    public double SampleSpeed(double elapsedSeconds)
    {
        var sent = BytesSent;
        var delta = sent - _lastSampleBytes;
        _lastSampleBytes = sent;
        CurrentBytesPerSecond = IsActive && elapsedSeconds > 0 ? delta / elapsedSeconds : 0;
        return CurrentBytesPerSecond;
    }

    /// <summary>
    /// Ends the session with the outcome of the HTTP response. The rules (NFR-11, US-2.4):
    /// 416 → failed with range_not_satisfiable; 5xx → failed with server_error; 304 (the client's cached copy is
    /// still valid, no body) → completed with nothing expected; client went away or fewer bytes than expected →
    /// interrupted (pause, cancel and network loss look the same to the server); otherwise completed.
    /// </summary>
    /// <exception cref="InvalidSessionTransitionException">The session has already ended.</exception>
    public TransferEnd Finish(TransferOutcome outcome, DateTimeOffset now)
    {
        var expected = outcome.ContentLength ?? _bytesExpectedAtStart;
        TransferEnd end;

        if (outcome.StatusCode == 416)
        {
            end = new TransferEnd(SessionStatus.Failed, outcome.StatusCode, ErrorCodes.RangeNotSatisfiable, null, 0, now);
        }
        else if (outcome.StatusCode >= 500)
        {
            end = new TransferEnd(SessionStatus.Failed, outcome.StatusCode, ErrorCodes.ServerError, outcome.Range, expected, now);
        }
        else if (outcome.StatusCode == 304)
        {
            // Conditional request (If-None-Match / If-Modified-Since): the answer has no body by definition.
            end = new TransferEnd(SessionStatus.Completed, outcome.StatusCode, null, null, 0, now);
        }
        else if (outcome.ClientAborted || BytesSent < expected)
        {
            end = new TransferEnd(SessionStatus.Interrupted, outcome.StatusCode, null, outcome.Range, expected, now);
        }
        else
        {
            end = new TransferEnd(SessionStatus.Completed, outcome.StatusCode, null, outcome.Range, expected, now);
        }

        if (Interlocked.CompareExchange(ref _end, end, null) is not null)
        {
            throw new InvalidSessionTransitionException(Id, Status);
        }

        CurrentBytesPerSecond = 0;
        return end;
    }

    /// <summary>Time from the start to the end, or to <paramref name="now"/> while active.</summary>
    public TimeSpan Duration(DateTimeOffset now) => (End?.EndedAt ?? now) - StartedAt;

    /// <summary>Average speed over the whole session in bytes per second.</summary>
    public double AverageBytesPerSecond(DateTimeOffset now)
    {
        var seconds = Duration(now).TotalSeconds;
        return seconds > 0 ? BytesSent / seconds : 0;
    }
}

/// <summary>A session was asked to end a second time. This is a programming error, not a client error.</summary>
public sealed class InvalidSessionTransitionException(Guid sessionId, string currentStatus)
    : InvalidOperationException($"Session {sessionId} has already ended with status '{currentStatus}'.")
{
    /// <summary>The session that was finished twice.</summary>
    public Guid SessionId { get; } = sessionId;
}
