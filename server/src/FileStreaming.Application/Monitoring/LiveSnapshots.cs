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

    /// <summary>
    /// Replace client ids in the live stream with pseudonyms (<see cref="IClientIdMasker"/>). Off by default in this
    /// version; the stream already documents clientId as an opaque value, so switching it on does not break clients.
    /// </summary>
    public bool MaskClientIdInStream { get; set; }
}

/// <summary>
/// One snapshot ready to be sent: a sequence number (future SSE "id:" field), the snapshot and its JSON,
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

/// <summary>Builds the live snapshot from a sample and the active sessions.</summary>
public sealed class SnapshotBuilder(
    IActiveSessionRegistry active, IClientIdMasker masker, MonitoringOptions options, TimeProvider time)
{
    /// <summary>
    /// Snapshot at the end of <paramref name="sample"/>. Without a sample (before the first tick) the total speed is 0.
    /// The total speed comes from the global byte counter, so it includes sessions that ended during the interval.
    /// </summary>
    public MonitoringSnapshot Build(MetricsSample? sample)
    {
        var now = sample?.At ?? time.GetUtcNow();
        var transfers = active.Snapshot()
            .Select(s => SessionMapper.ToDto(s, now, options.MaskClientIdInStream ? masker.Mask(s.ClientId) : null))
            .ToList();

        return new MonitoringSnapshot(now, transfers.Count, Math.Round(sample?.TotalBytesPerSecond ?? 0, 1), transfers);
    }
}

/// <summary>
/// The real-time pipeline, run once per second by the monitoring timer:
/// ingestion (<see cref="TransferCounters"/>) → processing (<see cref="ThroughputSampler"/> and the registered
/// <see cref="IMetricsSampleObserver"/>s) → serving (<see cref="SnapshotBuilder"/> and <see cref="ISnapshotFeed"/>).
/// </summary>
public sealed partial class MonitoringPipeline(
    ThroughputSampler sampler,
    SnapshotBuilder builder,
    ISnapshotFeed feed,
    IEnumerable<IMetricsSampleObserver> observers,
    Microsoft.Extensions.Logging.ILogger<MonitoringPipeline> logger)
{
    private readonly IMetricsSampleObserver[] _observers = observers.ToArray();
    private long _sequence;

    /// <summary>The most recent sample, or null before the first tick.</summary>
    public MetricsSample? LatestSample { get; private set; }

    /// <summary>Runs one cycle: sample, notify observers, build and publish the snapshot.</summary>
    public SnapshotFrame Tick()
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

        var frame = CreateFrame(builder.Build(sample));
        feed.Publish(frame);
        return frame;
    }

    /// <summary>The frame to send first to a new subscriber: the latest one, or a fresh one before the first tick.</summary>
    public SnapshotFrame CurrentFrame() => feed.Latest ?? CreateFrame(builder.Build(LatestSample));

    private SnapshotFrame CreateFrame(MonitoringSnapshot snapshot) => new(
        Interlocked.Increment(ref _sequence),
        snapshot,
        JsonSerializer.SerializeToUtf8Bytes(snapshot, JsonDefaults.Options));

    [Microsoft.Extensions.Logging.LoggerMessage(
        EventId = 2101, Level = Microsoft.Extensions.Logging.LogLevel.Error,
        Message = "Metrics observer {Observer} failed; the sample was skipped for it")]
    private static partial void LogObserverFailed(
        Microsoft.Extensions.Logging.ILogger logger, Exception exception, string observer);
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
