using System.Collections.Concurrent;
using System.Threading.Channels;

/// <summary>Fan-out of monitoring snapshots to the open Server-Sent Events connections.</summary>
public sealed class LiveFeed
{
    private readonly ConcurrentDictionary<Guid, Channel<MonitoringSnapshot>> _subscribers = new();

    public int Subscribers => _subscribers.Count;

    public (Guid Id, ChannelReader<MonitoringSnapshot> Reader) Subscribe()
    {
        // A slow client only ever gets the newest snapshots; old ones are dropped.
        var channel = Channel.CreateBounded<MonitoringSnapshot>(new BoundedChannelOptions(4)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        var id = Guid.NewGuid();
        _subscribers[id] = channel;
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (_subscribers.TryRemove(id, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }

    public void Publish(MonitoringSnapshot snapshot)
    {
        foreach (var channel in _subscribers.Values)
        {
            channel.Writer.TryWrite(snapshot);
        }
    }
}
