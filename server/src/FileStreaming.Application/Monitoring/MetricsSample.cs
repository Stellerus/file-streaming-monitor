namespace FileStreaming.Application.Monitoring;

/// <summary>
/// What happened during one sampling interval (about one second). The sample is the unit of the processing stage
/// of the real-time module: the live snapshot is built from it, and observers (for example sliding-window
/// aggregates) receive it as well.
/// </summary>
/// <param name="At">End of the interval.</param>
/// <param name="ElapsedSeconds">Length of the interval, measured with a monotonic clock.</param>
/// <param name="BytesDelta">Bytes sent during the interval, including sessions that already ended.</param>
/// <param name="StartedDelta">Sessions started during the interval.</param>
/// <param name="CompletedDelta">Sessions completed during the interval.</param>
/// <param name="InterruptedDelta">Sessions interrupted during the interval.</param>
/// <param name="FailedDelta">Sessions failed during the interval.</param>
/// <param name="ActiveSessions">Sessions active at the end of the interval.</param>
/// <param name="SessionSpeeds">Current speed of every active session, bytes per second.</param>
public sealed record MetricsSample(
    DateTimeOffset At,
    double ElapsedSeconds,
    long BytesDelta,
    long StartedDelta,
    long CompletedDelta,
    long InterruptedDelta,
    long FailedDelta,
    int ActiveSessions,
    IReadOnlyList<double> SessionSpeeds)
{
    /// <summary>Total throughput of the server during the interval.</summary>
    public double TotalBytesPerSecond => ElapsedSeconds > 0 ? BytesDelta / ElapsedSeconds : 0;

    /// <summary>Sessions that ended during the interval.</summary>
    public long EndedDelta => CompletedDelta + InterruptedDelta + FailedDelta;
}

/// <summary>
/// Receives every sample. Extension point of the processing stage: windowed aggregates, alerts or exports subscribe
/// here without changes to the sampler or the timer.
/// </summary>
public interface IMetricsSampleObserver
{
    /// <summary>Called once per sample on the monitoring timer thread. Must be fast and must not throw.</summary>
    void OnSample(MetricsSample sample);
}
