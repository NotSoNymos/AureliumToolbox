#if FERRITE_BROWSER
using System.Collections.Generic;

namespace Robust.Client.Graphics.Clyde;

// A single viewer owns the whole pool. Fixed slabs bound both retained bytes and
// peak allocation when a map rapidly replaces targets. Never evict an open stream.
internal sealed class BrowserProducerPool
{
    public const int Limit = 3;
    public const int Capacity = 512 * 1024;
    private readonly Dictionary<long, BrowserProducer> _active = new(Limit);
    private readonly Stack<BrowserProducer> _free = new(Limit);

    public BrowserProducer? Find(long id) => _active.GetValueOrDefault(id);

    public BrowserProducer? Rent(long id, uint frame)
    {
        if (_active.TryGetValue(id, out var current)) return current;
        if (_active.Count == Limit)
        {
            long victim = 0;
            uint age = 0;
            foreach (var (key, entry) in _active)
            {
                var elapsed = unchecked(frame - entry.Frame);
                if (elapsed <= age) continue;
                age = elapsed;
                victim = key;
            }
            if (age == 0) return null;
            Remove(victim);
        }
        var result = _free.TryPop(out var slab) ? slab : new BrowserProducer(Capacity);
        _active.Add(id, result);
        return result;
    }

    public void Remove(long id)
    {
        if (!_active.Remove(id, out var producer)) return;
        producer.Reject();
        _free.Push(producer);
    }

    public void Clear()
    {
        foreach (var entry in _active.Values)
        {
            entry.Reject();
            _free.Push(entry);
        }
        _active.Clear();
    }
}
#endif
