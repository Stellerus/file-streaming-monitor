using System.Collections.Concurrent;
using FileStreaming.Application.Sessions;
using FileStreaming.Domain;

namespace FileStreaming.Infrastructure.Sessions;

/// <summary>Registry of active sessions in a concurrent dictionary.</summary>
public sealed class InMemoryActiveSessionRegistry : IActiveSessionRegistry
{
    private readonly ConcurrentDictionary<Guid, TransferSession> _sessions = new();

    /// <inheritdoc />
    public int Count => _sessions.Count;

    /// <inheritdoc />
    public void Add(TransferSession session) => _sessions[session.Id] = session;

    /// <inheritdoc />
    public void Remove(Guid id) => _sessions.TryRemove(id, out _);

    /// <inheritdoc />
    public TransferSession? Find(Guid id) => _sessions.TryGetValue(id, out var session) ? session : null;

    /// <inheritdoc />
    public IReadOnlyList<TransferSession> Snapshot() => _sessions.Values.OrderBy(s => s.StartedAt).ToList();
}

/// <summary>
/// Session journal without persistence (configuration Persistence__Provider=memory). Records are lost on restart;
/// useful for quick runs and as a reference implementation of <see cref="ISessionJournal"/>.
/// </summary>
public sealed class InMemorySessionJournal : ISessionJournal
{
    private readonly ConcurrentDictionary<Guid, TransferSession> _sessions = new();

    /// <inheritdoc />
    public Task AddAsync(TransferSession session, CancellationToken cancellationToken = default)
    {
        _sessions[session.Id] = session;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task SaveEndAsync(TransferSession session, CancellationToken cancellationToken = default)
    {
        // The stored object is the session itself, so its end state is already here.
        _sessions[session.Id] = session;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<TransferSession?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_sessions.TryGetValue(id, out var session) ? session : null);

    /// <inheritdoc />
    public Task<(IReadOnlyList<TransferSession> Items, int Total)> ListAsync(
        string? status, int skip, int take, CancellationToken cancellationToken = default)
    {
        var matching = _sessions.Values
            .Where(s => status is null || s.Status == status)
            .OrderByDescending(s => s.StartedAt)
            .ThenByDescending(s => s.Id)
            .ToList();
        IReadOnlyList<TransferSession> page = matching.Skip(skip).Take(take).ToList();
        return Task.FromResult((page, matching.Count));
    }

    /// <inheritdoc />
    public Task<SessionCounts> CountAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken = default)
    {
        var inPeriod = _sessions.Values
            .Where(s => (from is null || s.StartedAt >= from) && (to is null || s.StartedAt < to))
            .ToList();

        var errors = inPeriod
            .Where(s => s.Status == SessionStatus.Failed && s.End?.ErrorCode is not null)
            .GroupBy(s => s.End!.ErrorCode!)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count());

        return Task.FromResult(new SessionCounts(
            inPeriod.Count,
            inPeriod.Count(s => s.Status == SessionStatus.Active),
            inPeriod.Count(s => s.Status == SessionStatus.Completed),
            inPeriod.Count(s => s.Status == SessionStatus.Interrupted),
            inPeriod.Count(s => s.Status == SessionStatus.Failed),
            inPeriod.Where(s => !s.IsActive).Sum(s => s.BytesSent),
            errors));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<TransferSession>> ReadAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TransferSession>>(_sessions.Values.OrderBy(s => s.StartedAt).ToList());

    /// <inheritdoc />
    public Task<int> CloseUnfinishedAsync(DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Task.FromResult(0); // Nothing survives a restart.
}
