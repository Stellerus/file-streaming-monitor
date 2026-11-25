using System.Text.Json;

// Data models of the public contract. Property names are serialised in camelCase (see docs/api/reference/openapi.yaml).

public record HealthResponse(string Status);

public record FileItem(string Name, long SizeBytes, string ContentType, DateTimeOffset ModifiedAt);

public record SessionDto(
    Guid Id,
    string FileName,
    string? ClientId,
    string? TransferId,
    string Status,
    int? StatusCode,
    string? ErrorCode,
    long? RangeStart,
    long? RangeEnd,
    long BytesExpected,
    long BytesSent,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    long DurationMs,
    double AverageBytesPerSecond,
    double CurrentBytesPerSecond);

public record StatsDto(
    DateTimeOffset GeneratedAt,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int ActiveSessions,
    double TotalBytesPerSecond,
    int SessionsTotal,
    int Completed,
    int Interrupted,
    int Failed,
    double ErrorRate,
    long BytesSentTotal,
    IReadOnlyDictionary<string, int> ErrorsByType);

public record MonitoringSnapshot(
    DateTimeOffset GeneratedAt,
    int ActiveSessions,
    double TotalBytesPerSecond,
    IReadOnlyList<SessionDto> Transfers);

public record MonitoringSettings(bool Enabled);

public record MonitoringSettingsUpdate(bool? Enabled);

public static class SessionStatus
{
    public const string Active = "active";
    public const string Completed = "completed";
    public const string Interrupted = "interrupted";
    public const string Failed = "failed";

    public static readonly string[] All = [Active, Completed, Interrupted, Failed];
}

public static class ErrorCodes
{
    public const string InvalidFileName = "invalid_file_name";
    public const string FileNotFound = "file_not_found";
    public const string RangeNotSatisfiable = "range_not_satisfiable";
    public const string ServerError = "server_error";
    public const string Unauthorized = "unauthorized";
    public const string SessionNotFound = "session_not_found";
    public const string ValidationFailed = "validation_failed";
    public const string RateLimited = "rate_limited";
}

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
