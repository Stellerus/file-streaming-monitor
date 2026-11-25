using Microsoft.AspNetCore.Http;

namespace FileStreaming.Server.Tests;

public class FileCatalogTests
{
    [Theory]
    [InlineData("lecture.mp4", true)]
    [InlineData("archive 2026.zip", true)]
    [InlineData("..", false)]
    [InlineData(".", false)]
    [InlineData("../secret.txt", false)]
    [InlineData("..\\secret.txt", false)]
    [InlineData("sub/file.txt", false)]
    [InlineData(".env", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void Only_bare_visible_file_names_are_valid(string name, bool valid) =>
        Assert.Equal(valid, FileCatalog.IsValidName(name));
}

public class SessionCsvTests
{
    [Fact]
    public void Fields_with_commas_and_quotes_are_quoted()
    {
        var session = new SessionDto(
            Guid.Empty, "a,\"b\".txt", null, null, SessionStatus.Completed, 200, null, null, null,
            10, 10, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(1), 1000, 10, 0);

        var lines = SessionCsv.Write([session]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(SessionCsv.Header, lines[0]);
        Assert.Contains("\"a,\"\"b\"\".txt\"", lines[1]);
        Assert.EndsWith(",1000,10.0", lines[1]);
    }
}

public class SessionStoreTests
{
    private static HttpContext Response(int status, long? length, string? contentRange = null)
    {
        var http = new DefaultHttpContext();
        http.Response.StatusCode = status;
        http.Response.ContentLength = length;
        if (contentRange is not null)
        {
            http.Response.Headers.ContentRange = contentRange;
        }

        return http;
    }

    [Fact]
    public void Fully_sent_range_is_completed_and_keeps_its_range()
    {
        var store = new SessionStore();
        var session = store.Start("a.bin", null, null, 1000);
        session.AddBytes(100);

        store.Finish(session, Response(206, 100, "bytes 0-99/1000"));

        Assert.Equal(SessionStatus.Completed, session.Status);
        Assert.Equal(0, session.RangeStart);
        Assert.Equal(99, session.RangeEnd);
    }

    [Fact]
    public void Partly_sent_transfer_is_interrupted_not_failed()
    {
        var store = new SessionStore();
        var session = store.Start("a.bin", null, null, 1000);
        session.AddBytes(400);

        store.Finish(session, Response(200, 1000));

        Assert.Equal(SessionStatus.Interrupted, session.Status);
        Assert.Null(session.ErrorCode);
    }

    [Fact]
    public void Error_rate_counts_failed_sessions_among_finished_ones()
    {
        var store = new SessionStore();
        var ok = store.Start("a.bin", null, null, 10);
        ok.AddBytes(10);
        store.Finish(ok, Response(200, 10));
        store.RecordFailure("b.bin", null, null, 404, ErrorCodes.FileNotFound);
        store.Start("c.bin", null, null, 10); // still active: not counted in the rate

        var stats = store.Stats(null, null);

        Assert.Equal(3, stats.SessionsTotal);
        Assert.Equal(1, stats.ActiveSessions);
        Assert.Equal(0.5, stats.ErrorRate);
        Assert.Equal(1, stats.ErrorsByType[ErrorCodes.FileNotFound]);
    }

    [Fact]
    public void Speed_sample_uses_bytes_since_the_previous_sample()
    {
        var store = new SessionStore();
        var session = store.Start("a.bin", null, null, 10_000);
        session.AddBytes(1000);
        store.SampleSpeeds(1.0);
        session.AddBytes(500);
        store.SampleSpeeds(0.5);

        Assert.Equal(1000, session.CurrentBytesPerSecond);
    }
}
