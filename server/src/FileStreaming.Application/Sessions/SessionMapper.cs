using FileStreaming.Application.Contracts;
using FileStreaming.Application.Privacy;
using FileStreaming.Domain;

namespace FileStreaming.Application.Sessions;

/// <summary>Turns a domain session into the read model of the API.</summary>
public static class SessionMapper
{
    /// <summary>Read model of <paramref name="session"/> at time <paramref name="now"/> (durations of active sessions grow).</summary>
    /// <param name="session">The session.</param>
    /// <param name="now">Current time.</param>
    /// <param name="masker">
    /// Pseudonymises the client id. Every read model goes through here, so the id a client sent never leaves the
    /// server: not in the API, the export or the live stream (only the journal keeps it, BA 2.8).
    /// </param>
    public static SessionDto ToDto(TransferSession session, DateTimeOffset now, IClientIdMasker masker)
    {
        var end = session.End;
        return new SessionDto(
            session.Id,
            session.FileName,
            masker.Mask(session.ClientId),
            session.TransferId,
            session.Status,
            end?.StatusCode,
            end?.ErrorCode,
            end?.Range?.From,
            end?.Range?.To,
            session.BytesExpected,
            session.BytesSent,
            session.StartedAt,
            end?.EndedAt,
            (long)session.Duration(now).TotalMilliseconds,
            Math.Round(session.AverageBytesPerSecond(now), 1),
            session.IsActive ? Math.Round(session.CurrentBytesPerSecond, 1) : 0);
    }
}
