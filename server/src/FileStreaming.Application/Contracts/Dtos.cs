namespace FileStreaming.Application.Contracts;

// Data models of the public contract. Property names are serialised in camelCase (docs/api/reference/openapi.yaml).
// They are the read models of the use cases, so they live in the application layer and are used by the API as is.

/// <summary>One file of the catalog (GET /api/files).</summary>
public sealed record FileItem(string Name, long SizeBytes, string ContentType, DateTimeOffset ModifiedAt);

/// <summary>One transfer session as the administrator sees it (GET /api/admin/sessions).</summary>
public sealed record SessionDto(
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

/// <summary>Totals for a period (GET /api/admin/stats).</summary>
public sealed record StatsDto(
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

/// <summary>
/// Payload of every "snapshot" event of the live stream (GET /api/admin/monitoring/stream).
/// New fields may be added in minor API versions; clients must ignore unknown fields.
/// </summary>
public sealed record MonitoringSnapshot(
    DateTimeOffset GeneratedAt,
    int ActiveSessions,
    double TotalBytesPerSecond,
    IReadOnlyList<SessionDto> Transfers);

/// <summary>State of the monitoring switch.</summary>
public sealed record MonitoringSettings(bool Enabled);

/// <summary>Body of PUT /api/admin/monitoring.</summary>
public sealed record MonitoringSettingsUpdate(bool? Enabled);

/// <summary>One page of a list and the number of items matching the filter (X-Total-Count).</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, int Total);

/// <summary>A file produced by an export.</summary>
public sealed record ExportFile(byte[] Content, string ContentType, string FileName);
