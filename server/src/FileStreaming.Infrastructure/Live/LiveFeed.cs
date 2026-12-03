using System.Collections.Concurrent;
using System.Threading.Channels;
using FileStreaming.Application.Monitoring;

namespace FileStreaming.Infrastructure.Live;

/// <summary>
/// Fan-out of snapshot frames to the open Server-Sent Events connections. Every subscriber has its own small
/// bounded queue that drops the oldest frame when full, so one slow client never delays the others or the server.
/// </summary>
public sealed class LiveFeed : ISnapshotFeed
{
    private const int QueueLength = 4;
    private readonly ConcurrentDictionary<Guid, Channel<SnapshotFrame>> _subscribers = new();
    private SnapshotFrame? _latest;

    /// <inheritdoc />
    public SnapshotFrame? Latest => Volatile.Read(ref _latest);

    /// <inheritdoc />
    public int Subscribers => _subscribers.Count;

    /// <inheritdoc />
    public void Publish(SnapshotFrame frame)
    {
        Volatile.Write(ref _latest, frame);
        foreach (var channel in _subscribers.Values)
        {
            channel.Writer.TryWrite(frame);
        }
    }

    /// <inheritdoc />
    public ISnapshotSubscription Subscribe()
    {
        var channel = Channel.CreateBounded<SnapshotFrame>(new BoundedChannelOptions(QueueLength)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        var id = Guid.NewGuid();
        _subscribers[id] = channel;
        return new Subscription(this, id, channel.Reader);
    }

    private void Unsubscribe(Guid id)
    {
        if (_subscribers.TryRemove(id, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }

    private sealed class Subscription(LiveFeed feed, Guid id, ChannelReader<SnapshotFrame> reader) : ISnapshotSubscription
    {
        public IAsyncEnumerable<SnapshotFrame> ReadAllAsync(CancellationToken cancellationToken) =>
            reader.ReadAllAsync(cancellationToken);

        public void Dispose() => feed.Unsubscribe(id);
    }
}
