using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace FileStreaming.Server.Tests;

/// <summary>
/// Web application whose storage folder holds one known 1000-byte file (and a secret file outside it). Every factory
/// has its own SQLite session journal in a temporary folder.
/// </summary>
public class StorageFactory : WebApplicationFactory<Program>
{
    public const int Size = 1000;
    public const string AdminToken = "test-admin-token";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "fsm-tests-" + Guid.NewGuid().ToString("N"));

    public byte[] Sample { get; } = Enumerable.Range(0, Size).Select(i => (byte)(i % 251)).ToArray();

    public StorageFactory()
    {
        Directory.CreateDirectory(StoragePath);
        File.WriteAllBytes(Path.Combine(StoragePath, "sample.bin"), Sample);
        File.WriteAllText(Path.Combine(StoragePath, ".hidden"), "hidden");
        File.WriteAllText(Path.Combine(_root, "secret.txt"), "TOP-SECRET");
    }

    public string StoragePath => Path.Combine(_root, "files");

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:Path"] = StoragePath,
                ["Persistence:SqlitePath"] = Path.Combine(_root, "db", "sessions.db"),
                ["Admin:Token"] = AdminToken,
            });
            config.AddInMemoryCollection(ExtraSettings);
        });

    /// <summary>Extra configuration for derived factories (for example a low rate limit).</summary>
    protected virtual IDictionary<string, string?> ExtraSettings => new Dictionary<string, string?>();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); // release the database file before deleting it
        try { Directory.Delete(_root, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

public class RangeDeliveryTests(StorageFactory factory) : IClassFixture<StorageFactory>
{
    private const string Url = "/api/files/sample.bin/content";

    private HttpClient Client => factory.CreateClient();

    private static string? ContentRange(HttpResponseMessage r) => r.Content.Headers.ContentRange?.ToString();

    private async Task<HttpResponseMessage> GetRange(string url, long? from, long? to)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new RangeHeaderValue(from, to);
        return await Client.SendAsync(request);
    }

    [Fact]
    public async Task Catalog_lists_visible_files_with_size_and_type()
    {
        var items = await Client.GetFromJsonAsync<List<FileItem>>("/api/files");

        var item = Assert.Single(items!);
        Assert.Equal("sample.bin", item.Name);
        Assert.Equal(StorageFactory.Size, item.SizeBytes);
        Assert.Equal("application/octet-stream", item.ContentType);
    }

    [Fact]
    public async Task Whole_file_is_returned_with_200_and_range_support_advertised()
    {
        var response = await Client.GetAsync(Url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("bytes", response.Headers.AcceptRanges);
        Assert.Equal(factory.Sample, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Range_from_start_returns_206_with_content_range()
    {
        var response = await GetRange(Url, 0, 99);

        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal("bytes 0-99/1000", ContentRange(response));
        Assert.Equal(factory.Sample[..100], await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Open_ended_range_returns_the_rest()
    {
        var response = await GetRange(Url, 900, null);

        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal("bytes 900-999/1000", ContentRange(response));
        Assert.Equal(factory.Sample[900..], await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Suffix_range_returns_the_last_bytes()
    {
        var response = await GetRange(Url, null, 100);

        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal("bytes 900-999/1000", ContentRange(response));
        Assert.Equal(factory.Sample[900..], await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Interrupted_transfer_can_be_resumed_from_the_last_byte()
    {
        var first = await GetRange(Url, 0, 399);
        var second = await GetRange(Url, 400, null);

        var joined = (await first.Content.ReadAsByteArrayAsync())
            .Concat(await second.Content.ReadAsByteArrayAsync())
            .ToArray();
        Assert.Equal(factory.Sample, joined);
    }

    [Fact]
    public async Task Unsatisfiable_range_returns_416_with_total_length()
    {
        var response = await GetRange(Url, 5000, 6000);

        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, response.StatusCode);
        Assert.Equal("bytes */1000", ContentRange(response));
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("range_not_satisfiable", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("bytes=abc")]
    [InlineData("items=0-10")]
    [InlineData("bytes=10-5")]
    public async Task Invalid_or_unsupported_range_is_ignored_and_the_whole_file_returned(string header)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, Url);
        request.Headers.TryAddWithoutValidation("Range", header);

        var response = await Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(factory.Sample, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Missing_file_returns_404()
    {
        var response = await Client.GetAsync("/api/files/nope.bin/content");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("..%2Fsecret.txt")]
    [InlineData("..%5Csecret.txt")]
    [InlineData("%2E%2E%2Fsecret.txt")]
    [InlineData("%2Fetc%2Fpasswd")]
    [InlineData(".hidden")]
    public async Task Path_traversal_and_hidden_files_are_rejected(string name)
    {
        var response = await Client.GetAsync($"/api/files/{name}/content");

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.NotFound });
        Assert.DoesNotContain("TOP-SECRET", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Catalog_hides_dot_files()
    {
        var items = await Client.GetFromJsonAsync<List<FileItem>>("/api/files");

        Assert.DoesNotContain(items!, i => i.Name.StartsWith('.'));
    }
}
