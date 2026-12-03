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
        Assert.Equal("device-1", transfer.ClientId);
        Assert.Equal(1000, transfer.CurrentBytesPerSecond);
    }

    [Fact]
    public async Task Client_ids_can_be_masked_in_the_stream()
    {
        var app = new TestServices(new MonitoringOptions { MaskClientIdInStream = true });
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
    public void Monitoring_switch_starts_from_the_options_and_can_be_turned_off()
    {
        var monitoring = new MonitoringSwitch(new MonitoringOptions { Enabled = false });
        Assert.False(monitoring.Enabled);

        monitoring.Enabled = true;
        Assert.True(monitoring.Enabled);
    }
}
