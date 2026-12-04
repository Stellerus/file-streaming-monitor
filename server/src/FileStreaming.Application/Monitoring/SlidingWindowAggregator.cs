using FileStreaming.Application.Contracts;
using FileStreaming.Application.Sessions;

namespace FileStreaming.Application.Monitoring;

/// <summary>
/// Processing stage of the real-time module: sliding time windows over the per-second samples (the last 5 s for
/// "right now", the last 60 s for the trend). Receives every sample as an <see cref="IMetricsSampleObserver"/>,
/// keeps only the samples of the longest window in memory (about 60) and computes the aggregates on request.
/// Window membership is measured with the samples' monotonic interval lengths, not with wall-clock times, so an
/// adjustment of the system clock cannot move samples in or out of a window.
/// </summary>
public sealed class SlidingWindowAggregator : IMetricsSampleObserver
{
    /// <summary>Lengths of the windows in the live snapshot, in seconds.</summary>
    public static readonly IReadOnlyList<int> WindowSeconds = [5, 60];

    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(WindowSeconds.Max());

    // Interval lengths are measured, so they are never exactly 1.000 s; this tolerance keeps "5 samples = 5 s".
    private const double Epsilon = 0.001;

    private readonly Lock _gate = new();
    private readonly Queue<MetricsSample> _samples = new();
    private double _keptSeconds;

    /// <inheritdoc />
    public void OnSample(MetricsSample sample)
    {
        lock (_gate)
        {
            _samples.Enqueue(sample);
            _keptSeconds += sample.ElapsedSeconds;

            // Drop the oldest samples as long as the rest still covers the longest window.
            while (_samples.Count > 1 && _keptSeconds - _samples.Peek().ElapsedSeconds >= Longest.TotalSeconds - Epsilon)
            {
                _keptSeconds -= _samples.Dequeue().ElapsedSeconds;
            }
        }
    }

    /// <summary>Aggregates of every window, ending at the latest sample.</summary>
    public IReadOnlyList<MonitoringWindow> Current()
    {
        MetricsSample[] samples;
        lock (_gate)
        {
            samples = _samples.ToArray();
        }

        return WindowSeconds.Select(seconds => Aggregate(seconds, samples)).ToList();
    }

    /// <summary>
    /// Aggregates the newest samples that together cover <paramref name="seconds"/>: walking back from the latest
    /// sample, a sample belongs to the window while the time already covered is shorter than the window. With one
    /// sample per second a 5 s window holds the last 5 samples.
    /// </summary>
    internal static MonitoringWindow Aggregate(int seconds, IReadOnlyList<MetricsSample> samples)
    {
        if (samples.Count == 0)
        {
            return new MonitoringWindow(seconds, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        }

        var window = new List<MetricsSample>();
        var coveredBefore = 0.0;
        for (var i = samples.Count - 1; i >= 0 && coveredBefore < seconds - Epsilon; i--)
        {
            window.Add(samples[i]);
            coveredBefore += samples[i].ElapsedSeconds;
        }

        var covered = window.Sum(s => s.ElapsedSeconds);
        var bytes = window.Sum(s => s.BytesDelta);
        var completed = window.Sum(s => s.CompletedDelta);
        var interrupted = window.Sum(s => s.InterruptedDelta);
        var failed = window.Sum(s => s.FailedDelta);

        return new MonitoringWindow(
            seconds,
            Math.Round(covered, 3),
            bytes,
            Math.Round(covered > 0 ? bytes / covered : 0, 1),
            Math.Round(window.Max(s => s.TotalBytesPerSecond), 1),
            Math.Round(Percentile(window.SelectMany(s => s.SessionSpeeds), 0.95), 1),
            window.Max(s => s.ActiveSessions),
            window.Sum(s => s.StartedDelta),
            completed,
            interrupted,
            failed,
            StatisticsRules.ErrorRate(failed, completed + interrupted + failed));
    }

    /// <summary>Nearest-rank percentile (0 for no values): the smallest value with at least p of the values at or below it.</summary>
    internal static double Percentile(IEnumerable<double> values, double p)
    {
        var sorted = values.Order().ToArray();
        if (sorted.Length == 0)
        {
            return 0;
        }

        var rank = (int)Math.Ceiling(p * sorted.Length);
        return sorted[Math.Clamp(rank, 1, sorted.Length) - 1];
    }
}
