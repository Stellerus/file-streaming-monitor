using System.Net;
using System.Net.Http.Headers;

namespace FileStreaming.Server.Tests;

public class LowRateLimitFactory : StorageFactory
{
    protected override IDictionary<string, string?> ExtraSettings =>
        new Dictionary<string, string?> { ["RateLimit:AdminPermitPerMinute"] = "3" };
}

public class RateLimitTests(LowRateLimitFactory factory) : IClassFixture<LowRateLimitFactory>
{
    [Fact]
    public async Task Admin_api_answers_429_with_retry_after_when_the_limit_is_used_up()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", StorageFactory.AdminToken);

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/monitoring")).StatusCode);
        }

        var limited = await client.GetAsync("/api/admin/monitoring");

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.Contains("rate_limited", await limited.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task File_delivery_is_not_rate_limited()
    {
        var client = factory.CreateClient();

        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/files")).StatusCode);
        }
    }
}
