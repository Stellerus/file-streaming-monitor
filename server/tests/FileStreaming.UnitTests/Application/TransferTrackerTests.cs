namespace FileStreaming.UnitTests.Application;

public class TransferTrackerTests
{
    [Fact]
    public async Task Started_session_is_active_journaled_and_counted()
    {
        var app = new TestServices();

        var session = await app.Tracker.StartAsync("a.bin", "client", "dl-7", 1000);

        Assert.Same(session, app.Active.Find(session.Id));
        Assert.NotNull(await app.Journal.FindAsync(session.Id));
        Assert.Equal(1, app.Counters.Read().Started);
        Assert.Equal(TestServices.Start, session.StartedAt);
        Assert.Equal("dl-7", session.TransferId);
    }

    [Fact]
    public async Task Bytes_go_to_the_session_and_to_the_global_counter()
    {
        var app = new TestServices();
        var session = await app.Tracker.StartAsync("a.bin", null, null, 1000);

        app.Tracker.AddBytes(session, 300);
        app.Tracker.AddBytes(session, 200);

        Assert.Equal(500, session.BytesSent);
        Assert.Equal(500, app.Counters.Read().BytesSent);
    }

    [Fact]
    public async Task Finished_session_leaves_the_registry_and_is_counted_by_outcome()
    {
        var app = new TestServices();

        var session = await app.CompletedAsync(bytes: 100);
        var interrupted = await app.Tracker.StartAsync("b.bin", null, null, 100);
        await app.Tracker.FinishAsync(interrupted, new TransferOutcome(200, 100, null, ClientAborted: true));

        Assert.Equal(0, app.Active.Count);
        var totals = app.Counters.Read();
        Assert.Equal(1, totals.Completed);
        Assert.Equal(1, totals.Interrupted);
        Assert.Equal(SessionStatus.Completed, (await app.Journal.FindAsync(session.Id))!.Status);
    }

    [Fact]
    public async Task Refused_request_is_a_failed_session_with_its_code()
    {
        var app = new TestServices();

        var session = await app.Tracker.RejectAsync("missing.bin", null, "dl-9", 404, ErrorCodes.FileNotFound);

        Assert.Equal(SessionStatus.Failed, session.Status);
        Assert.Equal(1, app.Counters.Read().Failed);
        Assert.Equal(0, app.Active.Count);
        Assert.NotNull(await app.Journal.FindAsync(session.Id));
    }
}
