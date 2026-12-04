namespace FileStreaming.Application.Contracts;

// Data models of the public contract. Property names are serialised in camelCase (docs/api/reference/openapi.yaml).
// They are the read models of the use cases, so they live in the application layer and are used by the API as is.

/// <summary>One file of the catalog (GET /api/files).</summary>
public sealed record FileItem(string Name, long SizeBytes, string ContentType, DateTimeOffset ModifiedAt);

/// <summary>
/// One transfer session as the administrator sees it (GET /api/admin/sessions, export, live stream).
/// <see cref="ClientId"/> is always the pseudonym of the id the client sent, never the id itself.
/// </summary>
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
/// <see cref="GeneratedAt"/> is when the snapshot was built (the transfers are as of that moment);
/// <see cref="SampledAt"/> is the end of the one-second sample that the speeds and windows come from. An extra
/// snapshot after a session change has a new GeneratedAt and the SampledAt of the previous sample.
/// New fields may be added in minor API versions; clients must ignore unknown fields.
/// </summary>
public sealed record MonitoringSnapshot(
    DateTimeOffset GeneratedAt,
    DateTimeOffset SampledAt,
    int ActiveSessions,
    double TotalBytesPerSecond,
    IReadOnlyList<SessionDto> Transfers,
    IReadOnlyList<MonitoringWindow> Windows);

/// <summary>Aggregates of one sliding time window of the live stream (the last 5 s, the last 60 s).</summary>
/// <param name="Seconds">Length of the window.</param>
/// <param name="CoveredSeconds">Measured time inside the window; shorter than the window right after start-up.</param>
/// <param name="BytesSent">Bytes sent in the window, including sessions that already ended.</param>
/// <param name="AverageBytesPerSecond">Bytes sent divided by the covered time.</param>
/// <param name="PeakBytesPerSecond">Highest one-second throughput in the window.</param>
/// <param name="P95SessionBytesPerSecond">95th percentile of the per-second speeds of single sessions in the window.</param>
/// <param name="PeakActiveSessions">Largest number of simultaneous sessions in the window.</param>
/// <param name="SessionsStarted">Sessions started in the window.</param>
/// <param name="Completed">Sessions completed in the window.</param>
/// <param name="Interrupted">Sessions interrupted in the window.</param>
/// <param name="Failed">Sessions failed in the window, including refused requests.</param>
/// <param name="ErrorRate">Failed divided by ended sessions of the window (0 when none ended).</param>
public sealed record MonitoringWindow(
    int Seconds,
    double CoveredSeconds,
    long BytesSent,
    double AverageBytesPerSecond,
    double PeakBytesPerSecond,
    double P95SessionBytesPerSecond,
    int PeakActiveSessions,
    long SessionsStarted,
    long Completed,
    long Interrupted,
    long Failed,
    double ErrorRate);

/// <summary>State of the monitoring switch.</summary>
public sealed record MonitoringSettings(bool Enabled);

/// <summary>Body of PUT /api/admin/monitoring.</summary>
public sealed record MonitoringSettingsUpdate(bool? Enabled);

/// <summary>One page of a list and the number of items matching the filter (X-Total-Count).</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, int Total);

/// <summary>A file produced by an export.</summary>
public sealed record ExportFile(byte[] Content, string ContentType, string FileName);
