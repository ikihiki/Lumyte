using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Lumyte.Graphics.Pipelines")]

namespace Lumyte.Graphics.Abstractions;

internal sealed class ArgumentTableSessionCache(Action<long> reserve, Action<long> release) : IDisposable
{
    private readonly Dictionary<SessionSignature, Entry> _partitions = [];
    private readonly HashSet<SessionSignature> _used = [];

    public void Dispose()
    {
        foreach (SessionSignature key in _partitions.Keys.ToArray())
        {
            Release(key);
        }
    }

    internal void Begin() => _used.Clear();

    internal void Complete()
    {
        foreach (SessionSignature key in _partitions.Keys.Where(key => !_used.Contains(key)).ToArray())
        {
            Release(key);
        }
    }

    internal ArgumentPartition Acquire(int index, SessionSignature compatibility, ArgumentPartition candidate, IGraphicDevice device, CancellationToken token)
    {
        using var signature = new SessionSignatureBuilder("argument-partition/v1");
        signature.Add(compatibility);
        signature.Add(index);
        int count = 0;
        foreach (ResolvedArgument value in candidate.PlanningValues)
        {
            ArgumentKey key = value.Key;
            signature.AddReference(key.Resource);
            signature.AddReference(key.Type);
            signature.Add(key.Kind);
            signature.Add(key.Offset);
            signature.Add(key.Count);
            signature.Add(key.Stride);
            signature.Add((long)key.Access);
            count++;
        }

        signature.Add(count);
        SessionSignature match = signature.Finish();
        _used.Add(match);
        if (_partitions.TryGetValue(match, out Entry? cached))
        {
            return cached.Partition;
        }

        foreach (SessionSignature stale in _partitions.Where(pair => pair.Value.Index == index).Select(pair => pair.Key).ToArray())
        {
            Release(stale);
        }

        // Declared descriptor and registration metadata capacity, not a backend memory-size query.
        long bytes = checked(256L + (count * 128L));
        reserve(bytes);
        candidate.SessionOwned = true;
        _partitions.Add(match, new(index, candidate, bytes));
        candidate.Create(device, token);
        return candidate;
    }

    private void Release(SessionSignature key)
    {
        Entry entry = _partitions[key];
        entry.Partition.ReleaseSession();
        release(entry.Bytes);
        _partitions.Remove(key);
    }

    private sealed record Entry(int Index, ArgumentPartition Partition, long Bytes);
}
