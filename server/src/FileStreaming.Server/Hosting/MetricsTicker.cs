using FileStreaming.Application.Monitoring;

/// <summary>
/// Runs the real-time pipeline once per second (NFR-06: live data is at most one second old). The loop catches every
/// failure of a single cycle and continues: an exception in a background service would otherwise stop the whole
/// server (default behaviour of .NET hosting).
/// </summary>
public sealed class MetricsTicker(MonitoringPipeline pipeline, TimeProvider time, ILogger<MetricsTicker> logger)
    : BackgroundService
{
    /// <summary>Sampling interval.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    pipeline.Tick();
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Monitoring cycle failed; the next cycle runs as usual");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The server is stopping.
        }
    }
}
