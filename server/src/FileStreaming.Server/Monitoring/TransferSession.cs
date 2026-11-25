/// <summary>One HTTP delivery of a file (a whole file or one byte range). Mutable while the transfer runs.</summary>
public sealed class TransferSession
{
    private long _bytesSent;

    public required Guid Id { get; init; }
    public required string FileName { get; init; }
    public string? ClientId { get; init; }
    public string? TransferId { get; init; }
    public required DateTimeOffset StartedAt { get; init; }

    public string Status { get; set; } = SessionStatus.Active;
    public int? StatusCode { get; set; }
    public string? ErrorCode { get; set; }
    public long? RangeStart { get; set; }
    public long? RangeEnd { get; set; }
    public long BytesExpected { get; set; }
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>Bytes read from the file and handed to the response.</summary>
    public long BytesSent => Interlocked.Read(ref _bytesSent);

    /// <summary>Speed over the last sampling interval (about 1 s), set by <see cref="MetricsTicker"/>.</summary>
    public double CurrentBytesPerSecond { get; set; }

    internal long LastSampleBytes { get; set; }

    public void AddBytes(long count) => Interlocked.Add(ref _bytesSent, count);

    public SessionDto ToDto(DateTimeOffset now)
    {
        var end = EndedAt ?? now;
        var duration = end - StartedAt;
        var seconds = duration.TotalSeconds;
        var sent = BytesSent;

        return new SessionDto(
            Id,
            FileName,
            ClientId,
            TransferId,
            Status,
            StatusCode,
            ErrorCode,
            RangeStart,
            RangeEnd,
            BytesExpected,
            sent,
            StartedAt,
            EndedAt,
            (long)duration.TotalMilliseconds,
            seconds > 0 ? Math.Round(sent / seconds, 1) : 0,
            Status == SessionStatus.Active ? Math.Round(CurrentBytesPerSecond, 1) : 0);
    }
}
