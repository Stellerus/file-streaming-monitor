using FileStreaming.Application.Sessions;

namespace FileStreaming.Application.Monitoring;

/// <summary>
/// Turns the monotonic counters into one <see cref="MetricsSample"/> per call: differences since the previous call,
/// divided by the time measured with <see cref="TimeProvider"/>. Also updates the current speed of every active
/// session. Called only by the monitoring timer, so it keeps its state without locks.
/// </summary>
public sealed class ThroughputSampler
{
    private readonly TransferCounters _counters;
    private readonly IActiveSessionRegistry _active;
    private readonly TimeProvider _time;
    private long _lastTimestamp;
    private CounterTotals _last;

    /// <summary>Creates a sampler; the first sample covers the time since construction.</summary>
    public ThroughputSampler(TransferCounters counters, IActiveSessionRegistry active, TimeProvider time)
    {
        _counters = counters;
        _active = active;
        _time = time;
        _lastTimestamp = time.GetTimestamp();
        _last = counters.Read();
    }

    /// <summary>Takes a sample of the interval since the previous call.</summary>
    public MetricsSample Sample()
    {
        var timestamp = _time.GetTimestamp();
        var elapsed = _time.GetElapsedTime(_lastTimestamp, timestamp).TotalSeconds;
        var totals = _counters.Read();

        var speeds = _active.Snapshot().Select(s => s.SampleSpeed(elapsed)).ToList();

        var sample = new MetricsSample(
            _time.GetUtcNow(),
            elapsed,
            totals.BytesSent - _last.BytesSent,
            totals.Started - _last.Started,
            totals.Completed - _last.Completed,
            totals.Interrupted - _last.Interrupted,
            totals.Failed - _last.Failed,
            speeds.Count,
            speeds);

        _lastTimestamp = timestamp;
        _last = totals;
        return sample;
    }
}
