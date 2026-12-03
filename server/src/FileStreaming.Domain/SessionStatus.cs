namespace FileStreaming.Domain;

/// <summary>States of a transfer session. The values are part of the API contract (docs/api/reference/openapi.yaml).</summary>
public static class SessionStatus
{
    /// <summary>Data is being sent.</summary>
    public const string Active = "active";

    /// <summary>Every expected byte was sent.</summary>
    public const string Completed = "completed";

    /// <summary>The client stopped reading: pause, cancel or network loss (US-2.4, US-2.5).</summary>
    public const string Interrupted = "interrupted";

    /// <summary>The request could not be served: invalid name, missing file, unsatisfiable range or server error.</summary>
    public const string Failed = "failed";

    /// <summary>All states, for validation of filters.</summary>
    public static readonly IReadOnlyList<string> All = [Active, Completed, Interrupted, Failed];

    /// <summary>True for a known state.</summary>
    public static bool IsKnown(string? status) => status is not null && All.Contains(status);
}
