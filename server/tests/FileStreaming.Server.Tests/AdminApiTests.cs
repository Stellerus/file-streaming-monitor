using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace FileStreaming.Server.Tests;

public class AdminApiTests(StorageFactory factory) : IClassFixture<StorageFactory>
{
    private HttpClient Anonymous => factory.CreateClient();

    private HttpClient Admin
    {
        get
        {
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", StorageFactory.AdminToken);
            return client;
        }
    }

    [Theory]
    [InlineData("/api/admin/sessions")]
    [InlineData("/api/admin/stats")]
    [InlineData("/api/admin/monitoring")]
    [InlineData("/api/admin/monitoring/stream")]
    [InlineData("/api/admin/export/sessions")]
    public async Task Admin_endpoints_require_the_token(string url)
    {
        var withoutToken = await Anonymous.GetAsync(url);

        var wrong = factory.CreateClient();
        wrong.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "wrong");
        var withWrongToken = await wrong.GetAsync(url);

        Assert.Equal(HttpStatusCode.Unauthorized, withoutToken.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, withWrongToken.StatusCode);
        Assert.Equal("application/problem+json", withoutToken.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/api/admin/sessions")]
    [InlineData("/api/admin/stats")]
    [InlineData("/api/admin/export/sessions")]
    public async Task Token_in_the_query_string_is_accepted_only_by_the_live_stream(string url)
    {
        var response = await Anonymous.GetAsync($"{url}?access_token={StorageFactory.AdminToken}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Download_is_recorded_as_a_completed_session_with_range_and_volume()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/files/sample.bin/content");
        request.Headers.Range = new RangeHeaderValue(0, 99);
        request.Headers.Add("X-Client-Id", "test-client");
        request.Headers.Add("X-Transfer-Id", "transfer-1");

        var response = await Anonymous.SendAsync(request);
        await response.Content.ReadAsByteArrayAsync();
        var sessionId = Guid.Parse(response.Headers.GetValues("X-Session-Id").Single());

        var session = await WaitForFinishedSession(sessionId);
        Assert.Equal(SessionStatus.Completed, session.Status);
        Assert.Equal(206, session.StatusCode);
        Assert.Equal(100, session.BytesSent);
        Assert.Equal(100, session.BytesExpected);
        Assert.Equal(0, session.RangeStart);
        Assert.Equal(99, session.RangeEnd);
        Assert.Matches("^c_[0-9a-f]{12}$", session.ClientId); // pseudonym, never the id the client sent
        Assert.Equal("transfer-1", session.TransferId);
    }

    [Fact]
    public async Task Client_id_sent_by_a_client_never_appears_in_admin_responses()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/files/sample.bin/content");
        request.Headers.Add("X-Client-Id", "android-secret-id");
        var download = await Anonymous.SendAsync(request);
        await WaitForFinishedSession(Guid.Parse(download.Headers.GetValues("X-Session-Id").Single()));

        var bodies = await Task.WhenAll(
            Admin.GetStringAsync("/api/admin/sessions"),
            Admin.GetStringAsync("/api/admin/export/sessions?format=csv"),
            Admin.GetStringAsync("/api/admin/export/sessions?format=json"));

        Assert.All(bodies, body => Assert.DoesNotContain("android-secret-id", body));
        Assert.Contains("\"clientId\":\"c_", bodies[0]);
    }

    [Fact]
    public async Task Sessions_are_paged_with_limit_offset_and_total_count()
    {
        for (var i = 0; i < 3; i++)
        {
            var download = await Anonymous.GetAsync("/api/files/sample.bin/content");
            await WaitForFinishedSession(Guid.Parse(download.Headers.GetValues("X-Session-Id").Single()));
        }

        var first = await Admin.GetAsync("/api/admin/sessions?limit=2&offset=0");
        var second = await Admin.GetAsync("/api/admin/sessions?limit=2&offset=2");

        var total = int.Parse(first.Headers.GetValues("X-Total-Count").Single());
        var page1 = (await first.Content.ReadFromJsonAsync<List<SessionDto>>())!;
        var page2 = (await second.Content.ReadFromJsonAsync<List<SessionDto>>())!;
        Assert.True(total >= 3);
        Assert.Equal(2, page1.Count);
        Assert.NotEmpty(page2);
        Assert.Empty(page1.Select(s => s.Id).Intersect(page2.Select(s => s.Id)));
        Assert.True(page1[0].StartedAt >= page1[1].StartedAt);
    }

    [Fact]
    public async Task Failed_requests_are_counted_by_error_type()
    {
        await Anonymous.GetAsync("/api/files/missing.bin/content");

        var stats = await Admin.GetFromJsonAsync<StatsDto>("/api/admin/stats");

        Assert.True(stats!.Failed >= 1);
        Assert.True(stats.ErrorsByType[ErrorCodes.FileNotFound] >= 1);
        Assert.InRange(stats.ErrorRate, 0.0, 1.0);
    }

    [Fact]
    public async Task Unknown_session_returns_404_problem()
    {
        var response = await Admin.GetAsync($"/api/admin/sessions/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains(ErrorCodes.SessionNotFound, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/api/admin/sessions?status=unknown")]
    [InlineData("/api/admin/sessions?limit=0")]
    [InlineData("/api/admin/sessions?limit=5000")]
    [InlineData("/api/admin/sessions?offset=-1")]
    [InlineData("/api/admin/stats?from=2026-11-02T00:00:00Z&to=2026-11-01T00:00:00Z")]
    [InlineData("/api/admin/export/sessions?format=xml")]
    public async Task Invalid_query_returns_validation_problem(string url)
    {
        var response = await Admin.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(ErrorCodes.ValidationFailed, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Monitoring_can_be_switched_off_for_the_baseline_and_back_on()
    {
        try
        {
            var off = await Admin.PutAsJsonAsync("/api/admin/monitoring", new { enabled = false });
            Assert.Equal(HttpStatusCode.OK, off.StatusCode);
            Assert.False((await off.Content.ReadFromJsonAsync<MonitoringSettings>())!.Enabled);

            var untracked = await Anonymous.GetAsync("/api/files/sample.bin/content");
            Assert.Equal(HttpStatusCode.OK, untracked.StatusCode);
            Assert.False(untracked.Headers.Contains("X-Session-Id"));
        }
        finally
        {
            await Admin.PutAsJsonAsync("/api/admin/monitoring", new { enabled = true });
        }

        var tracked = await Anonymous.GetAsync("/api/files/sample.bin/content");
        Assert.True(tracked.Headers.Contains("X-Session-Id"));
    }

    [Fact]
    public async Task Monitoring_update_without_enabled_is_rejected()
    {
        var response = await Admin.PutAsJsonAsync("/api/admin/monitoring", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Sessions_are_exported_as_csv_and_json()
    {
        var download = await Anonymous.GetAsync("/api/files/sample.bin/content");
        await WaitForFinishedSession(Guid.Parse(download.Headers.GetValues("X-Session-Id").Single()));

        var csv = await Admin.GetAsync("/api/admin/export/sessions?format=csv");
        var json = await Admin.GetAsync("/api/admin/export/sessions?format=json");

        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        var lines = (await csv.Content.ReadAsStringAsync()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(FileStreaming.Application.Export.CsvSessionFormatter.Header, lines[0]);
        Assert.True(lines.Length >= 2);

        Assert.Equal("application/json", json.Content.Headers.ContentType?.MediaType);
        var rows = await json.Content.ReadFromJsonAsync<List<SessionDto>>();
        Assert.NotEmpty(rows!);
    }

    [Fact]
    public async Task Live_stream_sends_a_snapshot_event_at_once()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var request = new HttpRequestMessage(
            HttpMethod.Get, $"/api/admin/monitoring/stream?access_token={StorageFactory.AdminToken}");

        using var response = await Anonymous.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel.Token);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancel.Token));
        var retryLine = await reader.ReadLineAsync(cancel.Token);
        var blankLine = await reader.ReadLineAsync(cancel.Token);
        var idLine = await reader.ReadLineAsync(cancel.Token);
        var eventLine = await reader.ReadLineAsync(cancel.Token);
        var dataLine = await reader.ReadLineAsync(cancel.Token);

        Assert.Equal("retry: 2000", retryLine);
        Assert.Equal("", blankLine);
        Assert.Matches("^id: [0-9]+$", idLine);
        Assert.Equal("event: snapshot", eventLine);
        Assert.StartsWith("data: {", dataLine);
        Assert.Contains("\"activeSessions\"", dataLine);
        Assert.Contains("\"windows\":[{\"seconds\":5,", dataLine);
    }

    private async Task<SessionDto> WaitForFinishedSession(Guid id)
    {
        // The session is closed by Response.OnCompleted, which can run just after the client has the body.
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var session = await Admin.GetFromJsonAsync<SessionDto>($"/api/admin/sessions/{id}");
            if (session!.Status != SessionStatus.Active)
            {
                return session;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"Session {id} did not finish.");
    }
}
