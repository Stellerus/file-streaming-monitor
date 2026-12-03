namespace FileStreaming.UnitTests.Application;

public class SessionQueryServiceTests
{
    [Theory]
    [InlineData("unknown", null, null, "status")]
    [InlineData(null, 0, null, "limit")]
    [InlineData(null, 1001, null, "limit")]
    [InlineData(null, null, -1, "offset")]
    public async Task Invalid_list_parameters_are_validation_errors(string? status, int? limit, int? offset, string field)
    {
        var app = new TestServices();

        var result = await app.Queries.ListAsync(status, limit, offset);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorKind.Validation, result.Error!.Kind);
        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        Assert.Equal(field, result.Error.Field);
    }

    [Fact]
    public async Task Sessions_are_listed_newest_first_with_offset_paging_and_total()
    {
        var app = new TestServices();
        for (var i = 0; i < 3; i++)
        {
            await app.CompletedAsync($"f{i}.bin");
            app.Time.Advance(TimeSpan.FromSeconds(1));
        }

        var first = (await app.Queries.ListAsync(null, 2, 0)).Value;
        var second = (await app.Queries.ListAsync(null, 2, 2)).Value;

        Assert.Equal(3, first.Total);
        Assert.Equal(new[] { "f2.bin", "f1.bin" }, first.Items.Select(s => s.FileName));
        Assert.Equal("f0.bin", Assert.Single(second.Items).FileName);
    }

    [Fact]
    public async Task Status_filter_returns_only_matching_sessions()
    {
        var app = new TestServices();
        await app.CompletedAsync();
        await app.Tracker.RejectAsync("x.bin", null, null, 404, ErrorCodes.FileNotFound);

        var failed = (await app.Queries.ListAsync(SessionStatus.Failed, null, null)).Value;

        Assert.Equal(1, failed.Total);
        Assert.Equal(SessionStatus.Failed, Assert.Single(failed.Items).Status);
    }

    [Fact]
    public async Task Active_session_shows_its_live_bytes()
    {
        var app = new TestServices();
        var session = await app.Tracker.StartAsync("big.bin", null, null, 10_000);
        app.Tracker.AddBytes(session, 2500);

        var listed = Assert.Single((await app.Queries.ListAsync(null, null, null)).Value.Items);
        var single = (await app.Queries.GetAsync(session.Id)).Value;

        Assert.Equal(2500, listed.BytesSent);
        Assert.Equal(SessionStatus.Active, single.Status);
        Assert.Equal(2500, single.BytesSent);
    }

    [Fact]
    public async Task Client_ids_are_pseudonyms_in_lists_and_single_sessions_but_kept_in_the_journal()
    {
        var app = new TestServices();
        var session = await app.CompletedAsync(clientId: "android-7f3a91c2");

        var listed = Assert.Single((await app.Queries.ListAsync(null, null, null)).Value.Items);
        var single = (await app.Queries.GetAsync(session.Id)).Value;
        var stored = await app.Journal.FindAsync(session.Id);

        Assert.Equal(app.Masker.Mask("android-7f3a91c2"), listed.ClientId);
        Assert.Equal(listed.ClientId, single.ClientId);
        Assert.Equal("android-7f3a91c2", stored!.ClientId);
    }

    [Fact]
    public async Task Ended_session_is_read_from_the_journal_and_unknown_id_is_not_found()
    {
        var app = new TestServices();
        var session = await app.CompletedAsync();

        var found = await app.Queries.GetAsync(session.Id);
        var missing = await app.Queries.GetAsync(Guid.NewGuid());

        Assert.Equal(SessionStatus.Completed, found.Value.Status);
        Assert.Equal(AppErrorKind.SessionNotFound, missing.Error!.Kind);
        Assert.Throws<InvalidOperationException>(() => missing.Value);
    }

    [Fact]
    public async Task Statistics_count_outcomes_errors_and_bytes_including_active_sessions()
    {
        var app = new TestServices();
        await app.CompletedAsync(bytes: 100);
        await app.Tracker.RejectAsync("x.bin", null, null, 404, ErrorCodes.FileNotFound);
        var running = await app.Tracker.StartAsync("c.bin", null, null, 1000);
        app.Tracker.AddBytes(running, 40);

        var stats = (await app.Queries.StatsAsync(null, null)).Value;

        Assert.Equal(3, stats.SessionsTotal);
        Assert.Equal(1, stats.ActiveSessions);
        Assert.Equal(1, stats.Completed);
        Assert.Equal(1, stats.Failed);
        Assert.Equal(0.5, stats.ErrorRate);
        Assert.Equal(140, stats.BytesSentTotal);
        Assert.Equal(1, stats.ErrorsByType[ErrorCodes.FileNotFound]);
    }

    [Fact]
    public async Task Statistics_use_the_latest_sample_for_the_total_speed()
    {
        var app = new TestServices();
        var running = await app.Tracker.StartAsync("c.bin", null, null, 10_000);
        app.Tracker.AddBytes(running, 2000);
        app.Time.Advance(TimeSpan.FromSeconds(2));
        app.Pipeline.Tick();

        var all = (await app.Queries.StatsAsync(null, null)).Value;
        var period = (await app.Queries.StatsAsync(TestServices.Start.AddMinutes(-1), TestServices.Start.AddMinutes(1))).Value;

        Assert.Equal(1000, all.TotalBytesPerSecond);
        Assert.Equal(1000, period.TotalBytesPerSecond);
    }

    [Fact]
    public async Task Statistics_period_is_validated_and_filters_by_start_time()
    {
        var app = new TestServices();
        await app.CompletedAsync();

        var invalid = await app.Queries.StatsAsync(TestServices.Start, TestServices.Start);
        var later = (await app.Queries.StatsAsync(TestServices.Start.AddMinutes(1), null)).Value;

        Assert.Equal("from", invalid.Error!.Field);
        Assert.Equal(0, later.SessionsTotal);
        Assert.Equal(0, later.ErrorRate);
    }
}
