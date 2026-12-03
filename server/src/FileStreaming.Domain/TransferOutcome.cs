namespace FileStreaming.Domain;

/// <summary>An inclusive byte range of a partial delivery (HTTP 206, "Content-Range: bytes From-To/length").</summary>
/// <param name="From">First byte.</param>
/// <param name="To">Last byte (inclusive).</param>
public readonly record struct ByteRange(long From, long To)
{
    /// <summary>Number of bytes in the range.</summary>
    public long Length => To - From + 1;
}

/// <summary>
/// What the HTTP layer knows when a response has finished. The session decides its final state from it
/// (<see cref="TransferSession.Finish"/>), so the rules live in the domain and not in an endpoint.
/// </summary>
/// <param name="StatusCode">HTTP status code of the response.</param>
/// <param name="ContentLength">Length of the response body, if known.</param>
/// <param name="Range">Delivered range for a 206 response.</param>
/// <param name="ClientAborted">True when the client closed the connection before the end.</param>
public readonly record struct TransferOutcome(int StatusCode, long? ContentLength, ByteRange? Range, bool ClientAborted);

/// <summary>Final state of a session, set once when the session ends.</summary>
/// <param name="Status">One of <see cref="SessionStatus"/> except <see cref="SessionStatus.Active"/>.</param>
/// <param name="StatusCode">HTTP status code that was sent.</param>
/// <param name="ErrorCode">Error code for failed sessions, otherwise null.</param>
/// <param name="Range">Delivered range, if the response was partial.</param>
/// <param name="BytesExpected">Bytes the response was meant to carry.</param>
/// <param name="EndedAt">When the session ended.</param>
public sealed record TransferEnd(
    string Status,
    int? StatusCode,
    string? ErrorCode,
    ByteRange? Range,
    long BytesExpected,
    DateTimeOffset EndedAt);
