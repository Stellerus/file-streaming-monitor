using FileStreaming.Domain;

namespace FileStreaming.Application.Sessions;

/// <summary>
/// Sessions that are running right now, kept in memory because their byte counters change with every block sent.
/// The 1-second monitoring timer reads only this registry, never the database.
/// </summary>
public interface IActiveSessionRegistry
{
    /// <summary>Number of active sessions.</summary>
    int Count { get; }

    /// <summary>Adds a session that has just started.</summary>
    void Add(TransferSession session);

    /// <summary>Removes a session that has ended.</summary>
    void Remove(Guid id);

    /// <summary>The active session with this id, or null.</summary>
    TransferSession? Find(Guid id);

    /// <summary>All active sessions, oldest first.</summary>
    IReadOnlyList<TransferSession> Snapshot();
}

/// <summary>Counts of sessions in a period, computed by the journal (SQL GROUP BY for SQLite).</summary>
/// <param name="Total">All sessions.</param>
/// <param name="Active">Sessions still marked active.</param>
/// <param name="Completed">Completed sessions.</param>
/// <param name="Interrupted">Interrupted sessions.</param>
/// <param name="Failed">Failed sessions.</param>
/// <param name="BytesSent">Bytes of ended sessions (active ones are added from the registry).</param>
/// <param name="ErrorsByType">Failed sessions per error code.</param>
public sealed record SessionCounts(
    int Total,
    int Active,
    int Completed,
    int Interrupted,
    int Failed,
    long BytesSent,
    IReadOnlyDictionary<string, int> ErrorsByType);

/// <summary>
/// Durable journal of transfer sessions (BA: "the session record ... is stored on the server"; NFR-08: records
/// survive a restart). A session is written when it starts and when it ends, never per block, so the journal
/// does not slow transfers down (NFR-04).
/// </summary>
public interface ISessionJournal
{
    /// <summary>Stores a new session (active or rejected).</summary>
    Task AddAsync(TransferSession session, CancellationToken cancellationToken = default);

    /// <summary>Stores the final state of a session that has ended.</summary>
    Task SaveEndAsync(TransferSession session, CancellationToken cancellationToken = default);

    /// <summary>The stored session, or null.</summary>
    Task<TransferSession?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>One page of sessions, newest first, optionally only one status; and the number of matches.</summary>
    Task<(IReadOnlyList<TransferSession> Items, int Total)> ListAsync(
        string? status, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>Counts for sessions that started in [from, to).</summary>
    Task<SessionCounts> CountAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken = default);

    /// <summary>All sessions, oldest first, for export.</summary>
    Task<IReadOnlyList<TransferSession>> ReadAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// After a restart, sessions that were active when the server stopped can never end normally: they are marked
    /// interrupted. Returns how many were changed.
    /// </summary>
    Task<int> CloseUnfinishedAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
}
