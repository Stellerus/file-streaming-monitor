using System.Text;
using FileStreaming.Application.Monitoring;

namespace FileStreaming.UnitTests.Application;

public class ThroughputSamplerTests
{
    [Fact]
    public async Task Sample_divides_bytes_since_the_previous_sample_by_the_elapsed_time()
    {
        var app = new TestServices();
        var session = await app.Tracker.StartAsync("a.bin", null, null, 10_000);

        app.Tracker.AddBytes(session, 3000);
        app.Time.Advance(TimeSpan.FromSeconds(2));
        var first = app.Sampler.Sample();

        app.Tracker.AddBytes(session, 500);
        app.Time.Advance(TimeSpan.FromSeconds(0.5));
        var second = app.Sampler.Sample();

        Assert.Equal(2.0, first.ElapsedSeconds, 3);
        Assert.Equal(3000, first.BytesDelta);
        Assert.Equal(1500, first.TotalBytesPerSecond);
        Assert.Equal(1000, second.TotalBytesPerSecond);
        Assert.Equal(1, second.ActiveSessions);
        Assert.Equal(1000, Assert.Single(second.SessionSpeeds));
        Assert.Equal(TestServices.Start.AddSeconds(2.5), second.At);
    }

    [Fact]
    public async Task Bytes_of_a_session_that_ended_between_samples_are_not_lost()
    {
        var app = new TestServices();

        await app.CompletedAsync(bytes: 700); // starts and ends within one interval (a short range request)
        app.Time.Advance(TimeSpan.FromSeconds(1));
        var sample = app.Sampler.Sample();

        Assert.Equal(700, sample.BytesDelta);
        Assert.Equal(700, sample.TotalBytesPerSecond);
        Assert.Equal(0, sample.ActiveSessions);
        Assert.Equal(1, sample.StartedDelta);
        Assert.Equal(1, sample.CompletedDelta);
        Assert.Equal(1, sample.EndedDelta);
    }

    [Fact]
    public async Task Outcome_counts_are_differences_between_samples()
    {
        var app = new TestServices();
        await app.Tracker.RejectAsync("x.bin", null, null, 400, ErrorCodes.InvalidFileName);
        var interrupted = await app.Tracker.StartAsync("b.bin", null, null, 10);
        await app.Tracker.FinishAsync(interrupted, new TransferOutcome(200, 10, null, true));

        var first = app.Sampler.Sample();
        var second = app.Sampler.Sample();

        Assert.Equal(1, first.FailedDelta);
        Assert.Equal(1, first.InterruptedDelta);
        Assert.Equal(0, second.FailedDelta + second.InterruptedDelta + second.BytesDelta);
        Assert.Equal(0, second.TotalBytesPerSecond); // zero interval: no division by zero
    }
}

public class SnapshotTests
{
    [Fact]
    public async Task Snapshot_lists_active_transfers_and_the_total_speed_of_the_sample()
    {
        var app = new TestServices();
        var session = await app.Tracker.StartAsync("a.bin", "device-1", null, 10_000);
        app.Tracker.AddBytes(session, 4000);
        app.Time.Advance(TimeSpan.FromSeconds(4));

        var snapshot = app.Builder.Build(app.Sampler.Sample());

        Assert.Equal(1, snapshot.ActiveSessions);
        Assert.Equal(1000, snapshot.TotalBytesPerSecond);
        var transfer = Assert.Single(snapshot.Transfers);
        Assert.Equal(1000, transfer.CurrentBytesPerSecond);
        Assert.Equal(SlidingWindowAggregator.WindowSeconds, snapshot.Windows.Select(w => w.Seconds));
    }

    [Fact]
    public async Task Client_ids_in_the_stream_are_pseudonyms()
    {
        var app = new TestServices();
        await app.Tracker.StartAsync("a.bin", "device-1", null, 10);

        var transfer = Assert.Single(app.Builder.Build(null).Transfers);

        Assert.Equal(app.Masker.Mask("device-1"), transfer.ClientId);
        Assert.StartsWith("c_", transfer.ClientId);
    }

    [Fact]
    public void Snapshot_before_the_first_sample_has_zero_speed()
    {
        var app = new TestServices();

        var snapshot = app.Builder.Build(null);

        Assert.Equal(0, snapshot.TotalBytesPerSecond);
        Assert.Empty(snapshot.Transfers);
        Assert.Equal(TestServices.Start, snapshot.GeneratedAt);
        Assert.All(snapshot.Windows, w => Assert.Equal(0, w.CoveredSeconds));
    }

    [Fact]
    public async Task Windows_in_the_published_snapshot_include_the_current_tick()
    {
        var app = new TestServices();
        var session = await app.Tracker.StartAsync("a.bin", null, null, 10_000);
        app.Tracker.AddBytes(session, 3000);
        app.Time.Advance(TimeSpan.FromSeconds(1));

        var frame = app.Pipeline.Tick();

        var shortWindow = frame.Snapshot.Windows[0];
        Assert.Equal(3000, shortWindow.BytesSent);
        Assert.Equal(1, shortWindow.SessionsStarted);
        Assert.Contains("\"windows\":[{\"seconds\":5,", System.Text.Encoding.UTF8.GetString(frame.Json.Span));
    }
}

public class SlidingWindowAggregatorTests
{
    private static MetricsSample Second(
        int index, long bytes, long started = 0, long completed = 0, long interrupted = 0, long failed = 0,
        params double[] speeds) =>
        new(TestServices.Start.AddSeconds(index), 1, bytes, started, completed, interrupted, failed, speeds.Length, speeds);

    [Fact]
    public void Short_window_holds_the_last_five_seconds_and_long_window_everything_up_to_a_minute()
    {
        var aggregator = new SlidingWindowAggregator();
        for (var i = 1; i <= 10; i++)
        {
            aggregator.OnSample(Second(i, bytes: i * 100));
        }

        var windows = aggregator.Current();

        Assert.Equal(5, windows[0].Seconds);
        Assert.Equal(600 + 700 + 800 + 900 + 1000, windows[0].BytesSent);
        Assert.Equal(5, windows[0].CoveredSeconds);
        Assert.Equal(800, windows[0].AverageBytesPerSecond);
        Assert.Equal(1000, windows[0].PeakBytesPerSecond);
        Assert.Equal(60, windows[1].Seconds);
        Assert.Equal(5500, windows[1].BytesSent);
        Assert.Equal(10, windows[1].CoveredSeconds); // only 10 s measured so far
    }

    [Fact]
    public void Samples_older_than_the_longest_window_are_dropped()
    {
        var aggregator = new SlidingWindowAggregator();
        for (var i = 1; i <= 70; i++)
        {
            aggregator.OnSample(Second(i, bytes: 1));
        }

        var minute = aggregator.Current()[1];

        Assert.Equal(60, minute.BytesSent);
        Assert.Equal(60, minute.CoveredSeconds);
    }

    [Fact]
    public void Outcomes_and_error_rate_are_counted_per_window()
    {
        var aggregator = new SlidingWindowAggregator();
        aggregator.OnSample(Second(1, 0, started: 4, failed: 2));          // only in the 60 s window
        for (var i = 2; i <= 6; i++)
        {
            aggregator.OnSample(Second(i, 0));
        }

        aggregator.OnSample(Second(7, 0, started: 2, completed: 3, interrupted: 1));

        var (recent, minute) = (aggregator.Current()[0], aggregator.Current()[1]);

        Assert.Equal(2, recent.SessionsStarted);
        Assert.Equal(0, recent.ErrorRate);
        Assert.Equal(6, minute.SessionsStarted);
        Assert.Equal((3L, 1L, 2L), (minute.Completed, minute.Interrupted, minute.Failed));
        Assert.Equal(0.3333, minute.ErrorRate);
    }

    [Fact]
    public void Session_speed_percentile_and_peak_concurrency_cover_all_samples_of_the_window()
    {
        var aggregator = new SlidingWindowAggregator();
        aggregator.OnSample(Second(1, 0, speeds: [100, 200]));
        aggregator.OnSample(Second(2, 0, speeds: [300, 400, 500]));

        var window = aggregator.Current()[0];

        Assert.Equal(500, window.P95SessionBytesPerSecond);
        Assert.Equal(3, window.PeakActiveSessions);
    }

    [Theory]
    [InlineData(new double[0], 0.95, 0.0)]
    [InlineData(new double[] { 7 }, 0.95, 7.0)]
    [InlineData(new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }, 0.95, 10.0)]
    [InlineData(new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }, 0.5, 5.0)]
    public void Percentile_uses_the_nearest_rank(double[] values, double p, double expected) =>
        Assert.Equal(expected, SlidingWindowAggregator.Percentile(values, p));

    [Fact]
    public void Empty_aggregator_reports_every_window_with_zeros()
    {
        var windows = new SlidingWindowAggregator().Current();

        Assert.Equal(2, windows.Count);
        Assert.All(windows, w => Assert.Equal((0L, 0.0, 0.0), (w.BytesSent, w.AverageBytesPerSecond, w.ErrorRate)));
    }
}

public class MonitoringPipelineTests
{
    private sealed class RecordingObserver : IMetricsSampleObserver
    {
        public List<MetricsSample> Samples { get; } = [];

        public void OnSample(MetricsSample sample) => Samples.Add(sample);
    }

    private sealed class FailingObserver : IMetricsSampleObserver
    {
        public void OnSample(MetricsSample sample) => throw new InvalidOperationException("broken observer");
    }

    [Fact]
    public void Tick_publishes_a_numbered_frame_with_the_json_of_the_snapshot()
    {
        var app = new TestServices();

        var first = app.Pipeline.Tick();
        var second = app.Pipeline.Tick();

        Assert.Equal(first.Sequence + 1, second.Sequence);
        Assert.Same(second, app.Feed.Latest);
        var json = Encoding.UTF8.GetString(second.Json.Span);
        Assert.Contains("\"activeSessions\":0", json);
        Assert.Contains("\"transfers\":[]", json);
        Assert.NotNull(app.Pipeline.LatestSample);
    }

    [Fact]
    public void Observers_receive_every_sample_and_a_failing_one_does_not_stop_the_pipeline()
    {
        var recorder = new RecordingObserver();
        var app = new TestServices(observers: [new FailingObserver(), recorder]);

        app.Pipeline.Tick();
        app.Pipeline.Tick();

        Assert.Equal(2, recorder.Samples.Count);
        Assert.NotNull(app.Feed.Latest);
    }

    [Fact]
    public async Task A_started_or_ended_session_is_published_at_once_without_waiting_for_the_next_tick()
    {
        var app = new TestServices();
        app.Pipeline.Tick();
        var afterTick = app.Feed.Latest!.Sequence;
        app.Time.Advance(TimeSpan.FromMilliseconds(300));

        var session = await app.Tracker.StartAsync("a.bin", null, "dl-7", 1000);
        var started = app.Feed.Latest!;
        app.Time.Advance(TimeSpan.FromMilliseconds(300));
        await app.Tracker.FinishAsync(session, new TransferOutcome(200, 1000, null, true));
        var ended = app.Feed.Latest!;

        Assert.Equal(afterTick + 1, started.Sequence);
        Assert.Equal("dl-7", Assert.Single(started.Snapshot.Transfers).TransferId);
        Assert.Equal(TestServices.Start.AddMilliseconds(300), started.Snapshot.GeneratedAt);
        Assert.Equal(TestServices.Start, started.Snapshot.SampledAt); // speeds still from the last sample
        Assert.Equal(started.Sequence + 1, ended.Sequence);
        Assert.Empty(ended.Snapshot.Transfers);
    }

    [Fact]
    public async Task Session_changes_publish_at_most_one_extra_snapshot_per_gap()
    {
        var app = new TestServices();
        app.Pipeline.Tick();
        var afterTick = app.Feed.Latest!.Sequence;

        await app.Tracker.StartAsync("a.bin", null, null, 10); // inside the gap after the tick: skipped
        app.Time.Advance(MonitoringPipeline.MinimumGap);
        await app.Tracker.StartAsync("b.bin", null, null, 10);  // published, with both sessions
        await app.Tracker.StartAsync("c.bin", null, null, 10);  // inside the gap again: skipped

        Assert.Equal(afterTick + 1, app.Feed.Latest!.Sequence);
        Assert.Equal(2, app.Feed.Latest.Snapshot.ActiveSessions);
        Assert.Equal(3, app.Pipeline.Tick().Snapshot.ActiveSessions); // the next tick shows everything
    }

    [Fact]
    public void Current_frame_is_the_latest_one_or_a_fresh_one_before_the_first_tick()
    {
        var app = new TestServices();

        var before = app.Pipeline.CurrentFrame();
        var published = app.Pipeline.Tick();

        Assert.Equal(0, before.Snapshot.ActiveSessions);
        Assert.Same(published, app.Pipeline.CurrentFrame());
    }

    [Fact]
    public async Task Subscribers_receive_published_frames()
    {
        var app = new TestServices();
        using var subscription = app.Feed.Subscribe();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var published = app.Pipeline.Tick();
        await using var frames = subscription.ReadAllAsync(cancel.Token).GetAsyncEnumerator(cancel.Token);
        Assert.True(await frames.MoveNextAsync());

        Assert.Same(published, frames.Current);
        Assert.Equal(1, app.Feed.Subscribers);
    }

    [Fact]
    public async Task A_slow_subscriber_gets_only_the_newest_frames_and_unsubscribes_on_dispose()
    {
        var app = new TestServices();
        var snapshot = app.Builder.Build(null);
        var subscription = app.Feed.Subscribe();

        for (var i = 1; i <= 10; i++)
        {
            app.Feed.Publish(new SnapshotFrame(i, snapshot, ReadOnlyMemory<byte>.Empty)); // nobody reads meanwhile
        }

        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        var received = new List<long>();
        try
        {
            await foreach (var frame in subscription.ReadAllAsync(cancel.Token))
            {
                received.Add(frame.Sequence);
            }
        }
        catch (OperationCanceledException)
        {
            // The queue is empty: the stream would wait for the next frame.
        }

        Assert.Equal(new long[] { 7, 8, 9, 10 }, received);
        Assert.Equal(1, app.Feed.Subscribers);
        subscription.Dispose();
        Assert.Equal(0, app.Feed.Subscribers);
    }

    [Fact]
    public void Monitoring_switch_starts_from_the_options_and_can_be_turned_off()
    {
        var monitoring = new MonitoringSwitch(new MonitoringOptions { Enabled = false });
        Assert.False(monitoring.Enabled);

        monitoring.Enabled = true;
        Assert.True(monitoring.Enabled);
    }
}
