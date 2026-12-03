namespace FileStreaming.Domain;

/// <summary>
/// Stable machine-readable error codes. They appear in the "code" field of every Problem Details response and in
/// session records (docs/api/guides/errors.md).
/// </summary>
public static class ErrorCodes
{
    /// <summary>The file name contains a path, dot segments or starts with a dot.</summary>
    public const string InvalidFileName = "invalid_file_name";

    /// <summary>No such file in the catalog.</summary>
    public const string FileNotFound = "file_not_found";

    /// <summary>The requested byte range starts at or after the end of the file (HTTP 416).</summary>
    public const string RangeNotSatisfiable = "range_not_satisfiable";

    /// <summary>An unexpected server-side failure (HTTP 5xx).</summary>
    public const string ServerError = "server_error";

    /// <summary>Missing or wrong administrator token.</summary>
    public const string Unauthorized = "unauthorized";

    /// <summary>No session with the given id.</summary>
    public const string SessionNotFound = "session_not_found";

    /// <summary>A query or body parameter is invalid.</summary>
    public const string ValidationFailed = "validation_failed";

    /// <summary>The administrator API rate limit is used up.</summary>
    public const string RateLimited = "rate_limited";
}
