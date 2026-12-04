using System.Text;
using System.Text.Json;
using FileStreaming.Application.Export;
using FileStreaming.Application.Files;
using FileStreaming.Application.Privacy;

namespace FileStreaming.UnitTests.Application;

public class CatalogServiceTests
{
    private sealed class FakeStorage : IFileStorage
    {
        public static readonly StoredFile Video = new("lecture.mp4", 2048, "video/mp4", TestServices.Start);

        public string? OpenedName { get; private set; }

        public IReadOnlyList<StoredFile> List() => [Video];

        public StoredFile? Find(string name) => name == Video.Name ? Video : null;

        public Stream OpenRead(StoredFile file)
        {
            OpenedName = file.Name;
            return new MemoryStream([1, 2, 3]);
        }
    }

    [Fact]
    public void Lists_files_with_size_and_type()
    {
        var item = Assert.Single(new CatalogService(new FakeStorage()).List());

        Assert.Equal(new FileItem("lecture.mp4", 2048, "video/mp4", TestServices.Start), item);
    }

    [Theory]
    [InlineData("../secret.txt", AppErrorKind.InvalidFileName, ErrorCodes.InvalidFileName)]
    [InlineData(".env", AppErrorKind.InvalidFileName, ErrorCodes.InvalidFileName)]
    [InlineData("missing.bin", AppErrorKind.FileNotFound, ErrorCodes.FileNotFound)]
    public void Invalid_or_missing_names_are_expected_failures(string name, AppErrorKind kind, string code)
    {
        var catalog = new CatalogService(new FakeStorage());

        var described = catalog.Describe(name);
        var resolved = catalog.Resolve(name);

        Assert.Equal(kind, described.Error!.Kind);
        Assert.Equal(code, resolved.Error!.Code);
    }

    [Fact]
    public void Existing_file_is_described_resolved_and_opened()
    {
        var storage = new FakeStorage();
        var catalog = new CatalogService(storage);

        var resolved = catalog.Resolve("lecture.mp4").Value;
        using var stream = catalog.Open(resolved);

        Assert.Equal(2048, catalog.Describe("lecture.mp4").Value.SizeBytes);
        Assert.Equal("lecture.mp4", storage.OpenedName);
        Assert.Equal("\"800-" + TestServices.Start.UtcTicks.ToString("x") + "\"", resolved.EntityTag);
    }
}

public class ExportServiceTests
{
    [Fact]
    public async Task Csv_is_the_default_format_with_a_header_and_one_line_per_session()
    {
        var app = new TestServices();
        await app.CompletedAsync("a.bin", 100);
        await app.CompletedAsync("b.bin", 50);

        var file = (await app.Export.ExportAsync(null)).Value;
        var lines = Encoding.UTF8.GetString(file.Content).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("text/csv", file.ContentType);
        Assert.Equal("sessions-20261203-100000.csv", file.FileName);
        Assert.Equal(CsvSessionFormatter.Header, lines[0]);
        Assert.Equal(3, lines.Length);
    }

    [Fact]
    public async Task Json_export_has_the_shape_of_the_session_list()
    {
        var app = new TestServices();
        await app.CompletedAsync();

        var file = (await app.Export.ExportAsync("JSON")).Value;
        var rows = JsonSerializer.Deserialize<List<SessionDto>>(file.Content, JsonDefaults.Options)!;

        Assert.Equal("application/json", file.ContentType);
        Assert.EndsWith(".json", file.FileName);
        Assert.Equal(SessionStatus.Completed, Assert.Single(rows).Status);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://x\")", "'=HYPERLINK(\"http://x\")")]
    [InlineData("+1", "'+1")]
    [InlineData("-2+3", "'-2+3")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("\tcmd", "'\tcmd")]
    [InlineData("lecture-01.mp4", "lecture-01.mp4")]
    [InlineData("", "")]
    public void Text_that_could_run_as_a_spreadsheet_formula_is_neutralised(string value, string expected) =>
        Assert.Equal(expected, CsvSessionFormatter.NeutraliseFormula(value));

    [Fact]
    public void Client_supplied_names_in_the_csv_cannot_start_a_formula()
    {
        var session = new SessionDto(
            Guid.Empty, "=1+1", null, "=cmd|' /C calc'!A0", SessionStatus.Failed, 404, ErrorCodes.FileNotFound, null, null,
            0, 0, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 0, 0, 0);

        var line = CsvSessionFormatter.WriteText([session]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries)[1];

        Assert.Contains(",'=1+1,", line);
        Assert.Contains("'=cmd|' /C calc'!A0", line);
    }

    [Fact]
    public async Task Export_contains_pseudonyms_and_never_the_client_id_itself()
    {
        var app = new TestServices();
        await app.CompletedAsync(clientId: "android-7f3a91c2");

        var csv = Encoding.UTF8.GetString((await app.Export.ExportAsync("csv")).Value.Content);
        var json = Encoding.UTF8.GetString((await app.Export.ExportAsync("json")).Value.Content);

        Assert.DoesNotContain("android-7f3a91c2", csv + json);
        Assert.Contains(app.Masker.Mask("android-7f3a91c2")!, csv);
        Assert.Contains(app.Masker.Mask("android-7f3a91c2")!, json);
    }

    [Fact]
    public async Task Unknown_format_is_a_validation_error_that_names_the_known_ones()
    {
        var app = new TestServices();

        var result = await app.Export.ExportAsync("xml");

        Assert.Equal("format", result.Error!.Field);
        Assert.Equal("format must be 'csv' or 'json'.", result.Error.Detail);
    }

    [Fact]
    public void Fields_with_commas_and_quotes_are_quoted()
    {
        var session = new SessionDto(
            Guid.Empty, "a,\"b\".txt", null, null, SessionStatus.Completed, 200, null, null, null,
            10, 10, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(1), 1000, 10, 0);

        var lines = CsvSessionFormatter.WriteText([session]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Contains("\"a,\"\"b\"\".txt\"", lines[1]);
        Assert.EndsWith(",1000,10.0", lines[1]);
    }
}

public class ClientIdMaskerTests
{
    private static HmacClientIdMasker Masker(string? key) =>
        new(new PrivacyOptions { ClientIdKey = key }, NullLogger<HmacClientIdMasker>.Instance);

    [Fact]
    public void Same_id_and_key_give_the_same_short_pseudonym()
    {
        var masker = Masker("key-1");

        var first = masker.Mask("android-7f3a");

        Assert.Equal(first, masker.Mask("android-7f3a"));
        Assert.Matches("^c_[0-9a-f]{12}$", first);
        Assert.NotEqual(first, masker.Mask("android-7f3b"));
    }

    [Fact]
    public void Another_key_gives_another_pseudonym() =>
        Assert.NotEqual(Masker("key-1").Mask("android-7f3a"), Masker("key-2").Mask("android-7f3a"));

    [Fact]
    public void Missing_id_stays_missing_and_a_random_key_is_used_without_configuration()
    {
        var withoutKey = Masker(null);

        Assert.Null(withoutKey.Mask(null));
        Assert.Matches("^c_[0-9a-f]{12}$", withoutKey.Mask("x"));
    }
}

public class ResultTests
{
    [Fact]
    public void Success_carries_the_value_and_failure_the_error()
    {
        Result<int> ok = 42;
        Result<int> failed = AppErrors.Validation("limit", "too big");

        Assert.True(ok.IsSuccess);
        Assert.Equal(42, ok.Value);
        Assert.False(failed.IsSuccess);
        Assert.Equal(ErrorCodes.ValidationFailed, failed.Error!.Code);
        Assert.Throws<InvalidOperationException>(() => failed.Value);
    }

    [Fact]
    public void Range_error_carries_the_file_length_for_content_range()
    {
        var error = AppErrors.RangeNotSatisfiable("a.bin", 1000);

        Assert.Equal(AppErrorKind.RangeNotSatisfiable, error.Kind);
        Assert.Equal(1000, error.ResourceLength);
        Assert.Equal(ErrorCodes.SessionNotFound, AppErrors.SessionNotFound(Guid.Empty).Code);
    }
}
