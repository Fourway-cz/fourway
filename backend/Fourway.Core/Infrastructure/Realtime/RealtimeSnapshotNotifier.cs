using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Fourway.Core.Infrastructure.Realtime;

public sealed class RealtimeSnapshotNotifier
{
    private readonly ConcurrentDictionary<Guid, Channel<byte>> _subscribers = new();

    public Subscription Subscribe()
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<byte>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        _subscribers[id] = channel;
        return new Subscription(this, id, channel.Reader);
    }

    public void Publish()
    {
        foreach (var channel in _subscribers.Values)
        {
            channel.Writer.TryWrite(0);
        }
    }

    private void Unsubscribe(Guid id)
    {
        if (_subscribers.TryRemove(id, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }

    public sealed class Subscription : IDisposable
    {
        private readonly RealtimeSnapshotNotifier _notifier;
        private readonly Guid _id;

        internal Subscription(
            RealtimeSnapshotNotifier notifier,
            Guid id,
            ChannelReader<byte> updates)
        {
            _notifier = notifier;
            _id = id;
            Updates = updates;
        }

        public ChannelReader<byte> Updates { get; }

        public void Dispose() => _notifier.Unsubscribe(_id);
    }
}
