namespace Lumyte.Graphics.Abstractions;

/// <summary>Direct page owners with explicit stable native slots, not a declaration compatibility cache.</summary>
internal sealed class ArgumentTableOwnedPages(Action<long> reserve, Action<long> release) : IDisposable
{
    private readonly List<Page> _pages = [];

    public void Dispose() => Trim(0);

    internal void Trim(int count)
    {
        while (_pages.Count > count)
        {
            Page page = _pages[^1];
            page.Partition?.ReleaseSession();
            release(page.Bytes);
            _pages.RemoveAt(_pages.Count - 1);
            _pages.TrimExcess();
        }

        _pages.TrimExcess();
    }

    internal ArgumentPartition Acquire(int index, ArgumentPartition candidate, IGraphicDevice device, CancellationToken token)
    {
        while (_pages.Count <= index)
        {
            reserve(128);
            _pages.Add(new(null, 128));
        }

        Page page = _pages[index];
        if (page.Ready && page.Partition is { } current && current.TextureCount == candidate.TextureCount && current.SamplerCount == candidate.SamplerCount && current.BufferCount == candidate.BufferCount)
        {
            current.Refresh(candidate, token);
            return current;
        }

        page.Partition?.ReleaseSession();
        page.Partition = null;
        page.Ready = false;
        if (page.Bytes > 128)
        {
            release(page.Bytes - 128);
            page.Bytes = 128;
        }

        long bytes = checked(256L + (candidate.PlanningValues.Count() * 128L));
        reserve(bytes);
        page.Bytes += bytes;
        candidate.SessionOwned = true;
        page.Partition = candidate;
        candidate.Create(device, token);
        page.Ready = true;
        return candidate;
    }

    private sealed class Page(ArgumentPartition? partition, long bytes)
    {
        internal ArgumentPartition? Partition { get; set; } = partition;

        internal bool Ready { get; set; }

        internal long Bytes { get; set; } = bytes;
    }
}
