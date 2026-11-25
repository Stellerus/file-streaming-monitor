using System.Diagnostics;

/// <summary>Once per second: samples per-session speed and pushes a snapshot to live subscribers (NFR-06).</summary>
public sealed class MetricsTicker(SessionStore sessions, LiveFeed feed) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        var last = Stopwatch.GetTimestamp();

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var now = Stopwatch.GetTimestamp();
                sessions.SampleSpeeds(Stopwatch.GetElapsedTime(last, now).TotalSeconds);
                last = now;

                if (feed.Subscribers > 0)
                {
                    feed.Publish(sessions.Snapshot());
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Server is stopping.
        }
    }
}
