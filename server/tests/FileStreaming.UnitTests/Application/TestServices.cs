using FileStreaming.Application.Export;
using FileStreaming.Application.Monitoring;
using FileStreaming.Application.Privacy;
using FileStreaming.Application.Sessions;
using FileStreaming.Infrastructure.Live;
using FileStreaming.Infrastructure.Sessions;

namespace FileStreaming.UnitTests.Application;

/// <summary>The application layer wired with in-memory ports and a fake clock, as the server wires it with real ones.</summary>
internal sealed class TestServices
{
    public static readonly DateTimeOffset Start = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    public TestServices(MonitoringOptions? options = null, IEnumerable<IMetricsSampleObserver>? observers = null)
    {
        Options = options ?? new MonitoringOptions();
        Masker = new HmacClientIdMasker(new PrivacyOptions { ClientIdKey = "test-key" }, NullLogger<HmacClientIdMasker>.Instance);
        Sampler = new ThroughputSampler(Counters, Active, Time);
        Builder = new SnapshotBuilder(Active, Windows, Masker, Time);
        Pipeline = new MonitoringPipeline(
            Sampler,
            Builder,
            Feed,
            [Windows, .. (observers ?? Array.Empty<IMetricsSampleObserver>())],
            Time,
            NullLogger<MonitoringPipeline>.Instance);
        Tracker = new TransferTracker(Active, Journal, Counters, Pipeline, Masker, Time, NullLogger<TransferTracker>.Instance);
        Queries = new SessionQueryService(Journal, Active, Pipeline, Masker, Time);
        Export = new ExportService(Journal, Active, [new CsvSessionFormatter(), new JsonSessionFormatter()], Masker, Time);
    }

    public FakeTimeProvider Time { get; } = new(Start);

    public InMemoryActiveSessionRegistry Active { get; } = new();

    public InMemorySessionJournal Journal { get; } = new();

    public TransferCounters Counters { get; } = new();

    public SlidingWindowAggregator Windows { get; } = new();

    public LiveFeed Feed { get; } = new();

    public MonitoringOptions Options { get; }

    public HmacClientIdMasker Masker { get; }

    public TransferTracker Tracker { get; }

    public ThroughputSampler Sampler { get; }

    public SnapshotBuilder Builder { get; }

    public MonitoringPipeline Pipeline { get; }

    public SessionQueryService Queries { get; }

    public ExportService Export { get; }

    /// <summary>Starts a session, sends <paramref name="bytes"/> and ends it with a normal 200 response.</summary>
    public async Task<TransferSession> CompletedAsync(string file = "a.bin", long bytes = 100, string? clientId = null)
    {
        var session = await Tracker.StartAsync(file, clientId, "dl-1", bytes);
        Tracker.AddBytes(session, bytes);
        await Tracker.FinishAsync(session, new TransferOutcome(200, bytes, null, false));
        return session;
    }
}
