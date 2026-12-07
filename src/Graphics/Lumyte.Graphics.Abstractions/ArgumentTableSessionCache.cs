using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Lumyte.Graphics.Pipelines")]

namespace Lumyte.Graphics.Abstractions;

internal sealed class ArgumentTableSessionCache(Action<long> reserve, Action<long> release) : IDisposable
{
    private readonly Dictionary<int, Entry> _partitions = [];
    private readonly HashSet<int> _used = [];

    public void Dispose()
    {
        foreach (int key in _partitions.Keys.ToArray())
        {
            Release(key);
        }
    }

    internal void Begin() => _used.Clear();

    internal void Complete()
    {
        foreach (int key in _partitions.Keys.Where(key => !_used.Contains(key)).ToArray())
        {
            Release(key);
        }
    }

    internal ArgumentPartition Acquire(int index, object compatibility, ArgumentPartition candidate, IGraphicDevice device, CancellationToken token)
    {
        _used.Add(index);
        ArgumentKey[] keys = candidate.PlanningValues.Select(value => value.Key).ToArray();
        if (_partitions.TryGetValue(index, out Entry? cached))
        {
            if (Equals(compatibility, cached.Compatibility) && keys.AsSpan().SequenceEqual(cached.Keys))
            {
                return cached.Partition;
            }

            Release(index);
        }

        // Declared descriptor and registration metadata capacity, not a backend memory-size query.
        long bytes = checked(256L + (keys.Length * 128L));
        reserve(bytes);
        candidate.SessionOwned = true;
        _partitions.Add(index, new(keys, compatibility, candidate, bytes));
        candidate.Create(device, token);
        return candidate;
    }

    private void Release(int key)
    {
        Entry entry = _partitions[key];
        entry.Partition.ReleaseSession();
        release(entry.Bytes);
        _partitions.Remove(key);
    }

    private sealed record Entry(ArgumentKey[] Keys, object Compatibility, ArgumentPartition Partition, long Bytes);
}
