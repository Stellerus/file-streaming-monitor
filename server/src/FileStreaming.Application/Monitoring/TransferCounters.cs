namespace FileStreaming.Application.Monitoring;

/// <summary>Values of all counters at one moment.</summary>
/// <param name="BytesSent">Bytes sent since the server started.</param>
/// <param name="Started">Sessions started.</param>
/// <param name="Completed">Sessions completed.</param>
/// <param name="Interrupted">Sessions interrupted.</param>
/// <param name="Failed">Sessions failed, including requests refused before any data was sent.</param>
public readonly record struct CounterTotals(long BytesSent, long Started, long Completed, long Interrupted, long Failed);

/// <summary>
/// Ingestion side of the real-time module: monotonic counters of everything that happens to transfers since the
/// server started. Every block sent and every session outcome increments them, so per-second differences are exact
/// even for sessions that start and end between two samples (short range requests while seeking in a video).
/// Increments are lock-free (one atomic add), so counting costs almost nothing on the transfer path (NFR-04).
/// </summary>
public sealed class TransferCounters
{
    private long _bytesSent;
    private long _started;
    private long _completed;
    private long _interrupted;
    private long _failed;

    /// <summary>Adds bytes handed to a response.</summary>
    public void AddBytes(long count)
    {
        if (count > 0)
        {
            Interlocked.Add(ref _bytesSent, count);
        }
    }

    /// <summary>A session started.</summary>
    public void SessionStarted() => Interlocked.Increment(ref _started);

    /// <summary>A session ended with the given status (<see cref="FileStreaming.Domain.SessionStatus"/>).</summary>
    public void SessionEnded(string status)
    {
        switch (status)
        {
            case FileStreaming.Domain.SessionStatus.Completed:
                Interlocked.Increment(ref _completed);
                break;
            case FileStreaming.Domain.SessionStatus.Interrupted:
                Interlocked.Increment(ref _interrupted);
                break;
            case FileStreaming.Domain.SessionStatus.Failed:
                Interlocked.Increment(ref _failed);
                break;
        }
    }

    /// <summary>Current values.</summary>
    public CounterTotals Read() => new(
        Interlocked.Read(ref _bytesSent),
        Interlocked.Read(ref _started),
        Interlocked.Read(ref _completed),
        Interlocked.Read(ref _interrupted),
        Interlocked.Read(ref _failed));
}
