using System.Globalization;
using System.Text;

/// <summary>CSV export of sessions (US-5.2). One header line, one line per session, RFC 4180 quoting.</summary>
public static class SessionCsv
{
    public const string Header =
        "id,transferId,clientId,fileName,status,statusCode,errorCode,rangeStart,rangeEnd," +
        "bytesExpected,bytesSent,startedAt,endedAt,durationMs,averageBytesPerSecond";

    public static string Write(IEnumerable<SessionDto> sessions)
    {
        var csv = new StringBuilder();
        csv.Append(Header).Append("\r\n");

        foreach (var s in sessions)
        {
            string[] fields =
            [
                s.Id.ToString(),
                s.TransferId ?? "",
                s.ClientId ?? "",
                s.FileName,
                s.Status,
                Number(s.StatusCode),
                s.ErrorCode ?? "",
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

    private static string Escape(string field) =>
        field.IndexOfAny([',', '"', '\r', '\n']) < 0 ? field : "\"" + field.Replace("\"", "\"\"") + "\"";
}
