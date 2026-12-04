using System.Globalization;
using System.Text;
using System.Text.Json;
using FileStreaming.Application.Common;
using FileStreaming.Application.Contracts;
using FileStreaming.Application.Privacy;
using FileStreaming.Application.Sessions;

namespace FileStreaming.Application.Export;

/// <summary>One export format. New formats are added as new classes, without changes to <see cref="ExportService"/>.</summary>
public interface ISessionExportFormatter
{
    /// <summary>Value of the "format" query parameter, lowercase.</summary>
    string Format { get; }

    /// <summary>Media type of the file.</summary>
    string ContentType { get; }

    /// <summary>File extension without the dot.</summary>
    string Extension { get; }

    /// <summary>Serialises the sessions.</summary>
    byte[] Write(IReadOnlyList<SessionDto> sessions);
}

/// <summary>Export of all sessions for experiments (US-5.2): CSV for spreadsheets, JSON for scripts.</summary>
public sealed class ExportService(
    ISessionJournal journal,
    IActiveSessionRegistry active,
    IEnumerable<ISessionExportFormatter> formatters,
    IClientIdMasker masker,
    TimeProvider time)
{
    private readonly Dictionary<string, ISessionExportFormatter> _formatters =
        formatters.ToDictionary(f => f.Format, StringComparer.OrdinalIgnoreCase);

    /// <summary>All sessions, oldest first, in the requested format (default csv).</summary>
    public async Task<Result<ExportFile>> ExportAsync(string? format, CancellationToken cancellationToken = default)
    {
        var name = string.IsNullOrWhiteSpace(format) ? "csv" : format.Trim();
        if (!_formatters.TryGetValue(name, out var formatter))
        {
            var known = string.Join("' or '", _formatters.Keys.Order(StringComparer.Ordinal));
            return AppErrors.Validation("format", $"format must be '{known}'.");
        }

        var now = time.GetUtcNow();
        var sessions = await journal.ReadAllAsync(cancellationToken);
        var rows = sessions.Select(s => SessionMapper.ToDto(active.Find(s.Id) ?? s, now, masker)).ToList();
        var stamp = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

        return new ExportFile(formatter.Write(rows), formatter.ContentType, $"sessions-{stamp}.{formatter.Extension}");
    }
}

/// <summary>JSON export: an array of session objects, the same shape as GET /api/admin/sessions.</summary>
public sealed class JsonSessionFormatter : ISessionExportFormatter
{
    /// <inheritdoc />
    public string Format => "json";

    /// <inheritdoc />
    public string ContentType => "application/json";

    /// <inheritdoc />
    public string Extension => "json";

    /// <inheritdoc />
    public byte[] Write(IReadOnlyList<SessionDto> sessions) => JsonSerializer.SerializeToUtf8Bytes(sessions, JsonDefaults.Options);
}

/// <summary>CSV export: one header line, one line per session, comma separator, CRLF, RFC 4180 quoting.</summary>
public sealed class CsvSessionFormatter : ISessionExportFormatter
{
    /// <summary>Header line (column names of the export).</summary>
    public const string Header =
        "id,transferId,clientId,fileName,status,statusCode,errorCode,rangeStart,rangeEnd," +
        "bytesExpected,bytesSent,startedAt,endedAt,durationMs,averageBytesPerSecond";

    /// <inheritdoc />
    public string Format => "csv";

    /// <inheritdoc />
    public string ContentType => "text/csv";

    /// <inheritdoc />
    public string Extension => "csv";

    /// <inheritdoc />
    public byte[] Write(IReadOnlyList<SessionDto> sessions) => Encoding.UTF8.GetBytes(WriteText(sessions));

    /// <summary>The CSV text.</summary>
    public static string WriteText(IEnumerable<SessionDto> sessions)
    {
        var csv = new StringBuilder();
        csv.Append(Header).Append("\r\n");

        foreach (var s in sessions)
        {
            string[] fields =
            [
                s.Id.ToString(),
                Text(s.TransferId),
                Text(s.ClientId),
                Text(s.FileName),
                Text(s.Status),
                Number(s.StatusCode),
                Text(s.ErrorCode),
                Number(s.RangeStart),
                Number(s.RangeEnd),
                Number(s.BytesExpected),
                Number(s.BytesSent),
                s.StartedAt.ToString("O", CultureInfo.InvariantCulture),
                s.EndedAt?.ToString("O", CultureInfo.InvariantCulture) ?? "",
                Number(s.DurationMs),
                s.AverageBytesPerSecond.ToString("0.0", CultureInfo.InvariantCulture),
            ];
            csv.AppendJoin(',', fields.Select(Escape)).Append("\r\n");
        }

        return csv.ToString();
    }

    private static string Number(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";

    private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";

    /// <summary>
    /// Text that came from a client (file name, transfer id) must not run as a formula when a researcher opens the
    /// export in a spreadsheet (CSV injection, OWASP): a leading = + - @ tab or CR is prefixed with an apostrophe.
    /// </summary>
    public static string NeutraliseFormula(string value) =>
        value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;

    private static string Text(string? value) => value is null ? "" : NeutraliseFormula(value);

    private static string Escape(string field) =>
        field.IndexOfAny([',', '"', '\r', '\n']) < 0 ? field : "\"" + field.Replace("\"", "\"\"") + "\"";
}
