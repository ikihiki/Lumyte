using Lumyte.Maps.Mvt;

namespace Lumyte.Maps.Http;

/// <summary>Explicit bounded CPU snapshot cache; never performs HTTP or overrides server cache policy.</summary>
public sealed class MapLibreGlyphCache : IDisposable
{
    private readonly object _sync = new();
    private readonly int _maxEntries;
    private readonly long _maxBytes;
    private readonly TimeSpan _lifetime;
    private readonly TimeProvider _clock;
    private readonly LinkedList<Entry> _entries = new();
    private long _retained;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="MapLibreGlyphCache"/> class.</summary>
    /// <param name="maxEntries">Maximum snapshot entries, from1 to256.</param>
    /// <param name="maxBytes">Positive conservative entry/key/range charge limit.</param>
    /// <param name="lifetime">Positive monotonic lifetime at most one day; reads do not extend it.</param>
    /// <param name="clock">Optional monotonic clock for deterministic host control.</param>
    public MapLibreGlyphCache(int maxEntries, long maxBytes, TimeSpan lifetime, TimeProvider? clock = null)
    {
        if (maxEntries is < 1 or > 256 || maxBytes <= 0 || lifetime <= TimeSpan.Zero || lifetime > TimeSpan.FromDays(1))
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries));
        }

        _maxEntries = maxEntries;
        _maxBytes = maxBytes;
        _lifetime = lifetime;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Gets conservative cache-held charges; outstanding borrowed snapshots remain caller-budgeted.</summary>
    public long RetainedBytes
    {
        get
        {
            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                Prune();
                return _retained;
            }
        }
    }

    /// <summary>Stores a validated immutable snapshot only after the host authorizes its retention.</summary>
    /// <param name="request">Exact URL/font/range identity; encoded query strings remain part of the key.</param>
    /// <param name="range">Matching independent decoded snapshot, borrowed without copying.</param>
    /// <returns>False if one entry cannot fit; existing entries remain unchanged in that case.</returns>
    public bool Store(MapLibreGlyphRequest request, MapLibreGlyphRange range)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(range);
        if (request.FontStack != range.FontStack || request.Start != range.Start)
        {
            throw new ArgumentException("Glyph snapshot identity does not match its request.", nameof(range));
        }

        long charge = checked(range.RetainedBytes + 256 + (2L * request.Uri.AbsoluteUri.Length) + (2L * request.FontStack.Length));
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (charge > _maxBytes)
            {
                return false;
            }

            Prune();
            LinkedListNode<Entry>? existing = Find(request);
            if (existing is not null)
            {
                Remove(existing);
            }

            while (_entries.Count >= _maxEntries || charge > _maxBytes - _retained)
            {
                Remove(_entries.First!);
            }

            _entries.AddLast(new Entry(request.Uri.AbsoluteUri, request.FontStack, request.Start, range, charge, _clock.GetTimestamp()));
            _retained += charge;
            return true;
        }
    }

    /// <summary>Looks up exact identity and refreshes eviction priority, not expiration.</summary>
    /// <param name="request">Exact previously authorized CPU snapshot key.</param>
    /// <param name="range">Immutable borrowed snapshot; remains usable after eviction/disposal.</param>
    /// <returns>True on an unexpired hit. Hosts must still validate current transport policy before using any cached result.</returns>
    public bool TryGet(MapLibreGlyphRequest request, out MapLibreGlyphRange? range)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            Prune();
            LinkedListNode<Entry>? entry = Find(request);
            range = entry?.Value.Range;
            if (entry is null)
            {
                return false;
            }

            _entries.Remove(entry);
            _entries.AddLast(entry);
            return true;
        }
    }

    /// <summary>Releases all cache references without invalidating borrowed immutable CPU snapshots.</summary>
    public void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
            _entries.Clear();
            _retained = 0;
        }
    }

    private LinkedListNode<Entry>? Find(MapLibreGlyphRequest request)
    {
        for (LinkedListNode<Entry>? node = _entries.First; node is not null; node = node.Next)
        {
            if (node.Value.Uri == request.Uri.AbsoluteUri && node.Value.Font == request.FontStack && node.Value.Start == request.Start)
            {
                return node;
            }
        }

        return null;
    }

    private void Prune()
    {
        long now = _clock.GetTimestamp();
        for (LinkedListNode<Entry>? node = _entries.First; node is not null;)
        {
            LinkedListNode<Entry>? next = node.Next;
            if (_clock.GetElapsedTime(node.Value.Timestamp, now) >= _lifetime)
            {
                Remove(node);
            }

            node = next;
        }
    }

    private void Remove(LinkedListNode<Entry> node)
    {
        _retained -= node.Value.Charge;
        _entries.Remove(node);
    }

    private sealed record Entry(string Uri, string Font, int Start, MapLibreGlyphRange Range, long Charge, long Timestamp);
}
