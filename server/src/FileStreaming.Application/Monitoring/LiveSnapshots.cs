using System.Text.Json;
using FileStreaming.Application.Common;
using FileStreaming.Application.Contracts;
using FileStreaming.Application.Privacy;
using FileStreaming.Application.Sessions;

namespace FileStreaming.Application.Monitoring;

/// <summary>Settings of the monitoring module (configuration section "Monitoring").</summary>
public sealed class MonitoringOptions
{
    /// <summary>Session tracking at start-up (environment variable Monitoring__Enabled). Off = baseline E-0.</summary>
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// One snapshot ready to be sent: a sequence number (the SSE "id:" field), the snapshot and its JSON,
/// serialised once for all subscribers.
/// </summary>
/// <param name="Sequence">Increasing number of the frame.</param>
/// <param name="Snapshot">The snapshot.</param>
/// <param name="Json">UTF-8 JSON of the snapshot.</param>
public sealed record SnapshotFrame(long Sequence, MonitoringSnapshot Snapshot, ReadOnlyMemory<byte> Json);

/// <summary>An open subscription to the live feed. Disposing it unsubscribes.</summary>
public interface ISnapshotSubscription : IDisposable
{
    /// <summary>Frames as they are published. A slow reader only gets the newest frames.</summary>
    IAsyncEnumerable<SnapshotFrame> ReadAllAsync(CancellationToken cancellationToken);
}

/// <summary>Serving stage of the real-time module: delivers frames to every open stream (port, implemented in infrastructure).</summary>
public interface ISnapshotFeed
{
    /// <summary>The last published frame, sent first to a new subscriber.</summary>
    SnapshotFrame? Latest { get; }

    /// <summary>Number of open subscriptions.</summary>
    int Subscribers { get; }

    /// <summary>Sends a frame to every subscriber.</summary>
    void Publish(SnapshotFrame frame);

    /// <summary>Opens a subscription.</summary>
    ISnapshotSubscription Subscribe();
}

/// <summary>Builds the live snapshot from a sample, the active sessions and the sliding-window aggregates.</summary>
public sealed class SnapshotBuilder(
    IActiveSessionRegistry active, SlidingWindowAggregator windows, IClientIdMasker masker, TimeProvider time)
{
    /// <summary>
    /// Snapshot of now: the active sessions as they are at this moment, speeds and windows from
    /// <paramref name="sample"/> (the latest one-second sample; null before the first tick, then speeds are 0).
    /// The total speed comes from the global byte counter, so it includes sessions that ended during the interval.
    /// Client ids are pseudonyms: the stream reaches every open browser and may be shown on a projector.
    /// </summary>
    public MonitoringSnapshot Build(MetricsSample? sample)
    {
        var now = time.GetUtcNow();
        var transfers = active.Snapshot()
            .Select(s => SessionMapper.ToDto(s, now, masker))
            .ToList();

        return new MonitoringSnapshot(
            now,
            sample?.At ?? now,
            transfers.Count,
            Math.Round(sample?.TotalBytesPerSecond ?? 0, 1),
            transfers,
            windows.Current());
    }
}

/// <summary>
/// Lets the ingestion side ask for a snapshot right away when the set of active sessions changes, so a started or
/// ended transfer reaches the dashboards without waiting for the next one-second sample.
/// </summary>
public interface ILiveUpdateTrigger
{
    /// <summary>A session started or ended. Must be cheap and must not throw.</summary>
    void SessionsChanged();
}

/// <summary>
/// The real-time pipeline. Once per second, run by the monitoring timer:
/// ingestion (<see cref="TransferCounters"/>) → processing (<see cref="ThroughputSampler"/> and the registered
/// <see cref="IMetricsSampleObserver"/>s) → serving (<see cref="SnapshotBuilder"/> and <see cref="ISnapshotFeed"/>).
/// In between, a started or ended session publishes an extra snapshot at once (event-driven), with the speeds and
/// windows of the latest sample; at most one such extra snapshot per <see cref="MinimumGap"/>.
/// </summary>
public sealed partial class MonitoringPipeline(
    ThroughputSampler sampler,
    SnapshotBuilder builder,
    ISnapshotFeed feed,
    IEnumerable<IMetricsSampleObserver> observers,
    TimeProvider time,
    Microsoft.Extensions.Logging.ILogger<MonitoringPipeline> logger) : ILiveUpdateTrigger
{
    /// <summary>Shortest time between two snapshots caused by session changes (bursts of short range requests).</summary>
    public static readonly TimeSpan MinimumGap = TimeSpan.FromMilliseconds(200);

    private readonly IMetricsSampleObserver[] _observers = observers.ToArray();
    private readonly Lock _publishGate = new();
    private long _sequence;
    private long _lastPublishTimestamp;
    private bool _published;

    /// <summary>The most recent sample, or null before the first tick.</summary>
    public MetricsSample? LatestSample { get; private set; }

    /// <summary>Runs one cycle: sample, notify observers, build and publish the snapshot.</summary>
    public SnapshotFrame Tick()
    {
        lock (_publishGate)
        {
            var sample = sampler.Sample();
            LatestSample = sample;

            foreach (var observer in _observers)
            {
                try
                {
                    observer.OnSample(sample);
                }
                catch (Exception ex)
                {
                    // One faulty observer must not stop the live stream.
                    LogObserverFailed(logger, ex, observer.GetType().Name);
                }
            }

            return PublishLocked(sample);
        }
    }

    /// <inheritdoc />
    public void SessionsChanged()
    {
        try
        {
            lock (_publishGate)
            {
                // A burst of short requests (seeking in a video) publishes at most one extra snapshot per gap; changes
                // inside the gap appear with the next snapshot, at the latest with the next regular tick (≤ 1 s).
                if (_published && time.GetElapsedTime(_lastPublishTimestamp) < MinimumGap)
                {
                    return;
                }

                PublishLocked(LatestSample);
            }
        }
        catch (Exception ex)
        {
            // Called on the transfer path: a failure here must never break a download.
            LogEarlyPublishFailed(logger, ex);
        }
    }

    /// <summary>The frame to send first to a new subscriber: the latest one, or a fresh one before the first tick.</summary>
    public SnapshotFrame CurrentFrame() => feed.Latest ?? CreateFrame(builder.Build(LatestSample));

    private SnapshotFrame PublishLocked(MetricsSample? sample)
    {
        var frame = CreateFrame(builder.Build(sample));
        feed.Publish(frame);
        _lastPublishTimestamp = time.GetTimestamp();
        _published = true;
        return frame;
    }

    private SnapshotFrame CreateFrame(MonitoringSnapshot snapshot) => new(
        Interlocked.Increment(ref _sequence),
        snapshot,
        JsonSerializer.SerializeToUtf8Bytes(snapshot, JsonDefaults.Options));

    [Microsoft.Extensions.Logging.LoggerMessage(
        EventId = 2101, Level = Microsoft.Extensions.Logging.LogLevel.Error,
        Message = "Metrics observer {Observer} failed; the sample was skipped for it")]
    private static partial void LogObserverFailed(
        Microsoft.Extensions.Logging.ILogger logger, Exception exception, string observer);

    [Microsoft.Extensions.Logging.LoggerMessage(
        EventId = 2102, Level = Microsoft.Extensions.Logging.LogLevel.Error,
        Message = "Extra snapshot after a session change failed; the next tick publishes as usual")]
    private static partial void LogEarlyPublishFailed(Microsoft.Extensions.Logging.ILogger logger, Exception exception);
}

/// <summary>
/// Switch for session tracking. Turning it off gives the plain-HTTP baseline of experiment E-0 (US-5.3, NFR-04).
/// </summary>
public sealed class MonitoringSwitch(MonitoringOptions options)
{
    private volatile bool _enabled = options.Enabled;

    /// <summary>True when sessions are tracked.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }
}
