namespace Lumyte.Graphics.Text.Parley;

// Sources retain immutable font snapshots, not their parent shaping engine. This pool
// owns a bounded set of independently registered contexts and exclusively leases them.
// FontBytes counts input payloads, not native heap residency or managed allocation size.
internal sealed class ParleyUnicodeContextPool2D : IDisposable
{
    private readonly object _gate = new();
    private readonly List<Entry> _entries = [];
    private readonly int _maximumContexts;
    private readonly long _maximumFontBytes;
    private readonly int _maximumUses;
    private long _fontBytes;
    private long _registrations;
    private long _hits;
    private long _evictions;
    private long _clock;
    private bool _disposed;

    internal ParleyUnicodeContextPool2D(int maximumContexts = 4, long maximumFontBytes = 64 * 1024 * 1024, int maximumUses = 256)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumContexts);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumFontBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumUses);
        _maximumContexts = maximumContexts;
        _maximumFontBytes = maximumFontBytes;
        _maximumUses = maximumUses;
    }

    internal static ParleyUnicodeContextPool2D Shared { get; } = new();

    internal Statistics Snapshot
    {
        get
        {
            lock (_gate)
            {
                return new(_registrations, _hits, _evictions, _entries.Count, _entries.Count(entry => entry.Used), _fontBytes);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (Entry entry in _entries.ToArray())
            {
                if (!entry.Used)
                {
                    Remove(entry);
                }
            }

            // Outstanding leases remain usable and retire on return. Waiting callers
            // wake and observe disposal rather than borrowing a half-closed context.
            Monitor.PulseAll(_gate);
        }
    }

    internal Lease Rent(byte[] fontData, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fontData);
        using CancellationTokenRegistration wake = cancellationToken.UnsafeRegister(static state => ((ParleyUnicodeContextPool2D)state!).Wake(), this);
        lock (_gate)
        {
            while (true)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                cancellationToken.ThrowIfCancellationRequested();
                Entry? matching = _entries.FirstOrDefault(entry => ReferenceEquals(entry.FontData, fontData));
                if (matching is not null)
                {
                    if (matching.Used)
                    {
                        Monitor.Wait(_gate);
                        continue;
                    }

                    _hits++;
                    return Take(matching);
                }

                bool retained = fontData.LongLength <= _maximumFontBytes;
                if (_entries.Count < _maximumContexts && (!retained || fontData.LongLength <= _maximumFontBytes - _fontBytes))
                {
                    // Registration is serialized with admission. No unaccounted context
                    // can be created while another caller waits for its native owner.
                    var engine = new ParleyTextEngine2D();
                    try
                    {
                        string family = engine.AddFont(fontData);
                        var entry = new Entry(fontData, engine, family, retained);
                        _entries.Add(entry);
                        _fontBytes += retained ? fontData.LongLength : 0;
                        _registrations++;
                        Lease lease = Take(entry);
                        Log(1, fontData.LongLength);
                        return lease;
                    }
                    catch
                    {
                        engine.Dispose();
                        throw;
                    }
                }

                Entry? victim = null;
                foreach (Entry entry in _entries)
                {
                    if (!entry.Used && (victim is null || entry.LastUse < victim.LastUse))
                    {
                        victim = entry;
                    }
                }

                if (victim is not null)
                {
                    Remove(victim);
                    continue;
                }

                // Capacity covers active contexts too. In particular, an uncached large
                // font does not bypass the count limit and create unbounded native owners.
                Monitor.Wait(_gate);
            }
        }
    }

    private Lease Take(Entry entry)
    {
        entry.Used = true;
        entry.Uses++;
        return new(this, entry);
    }

    private void Return(Entry entry, bool discard)
    {
        lock (_gate)
        {
            entry.Used = false;
            entry.LastUse = ++_clock;
            if (_disposed || discard || !entry.Retained || entry.Uses >= _maximumUses)
            {
                // Bound native layout caches and the engine's option/source dictionaries
                // as well as registered fonts. Recycling never invalidates returned shapes.
                Remove(entry);
            }

            Log(2, entry.FontData.LongLength);
            Monitor.PulseAll(_gate);
        }
    }

    private void Remove(Entry entry)
    {
        entry.Engine.Dispose();
        _entries.Remove(entry);
        _fontBytes -= entry.Retained ? entry.FontData.LongLength : 0;
        _evictions++;
    }

    private void Wake()
    {
        lock (_gate)
        {
            Monitor.PulseAll(_gate);
        }
    }

    private void Log(int operation, long fontBytes)
    {
        if (ParleyUnicodeContextProfiling.Log.IsEnabled())
        {
            ParleyUnicodeContextProfiling.Log.Context(operation, fontBytes, _registrations, _hits, _evictions, _entries.Count, _entries.Count(entry => entry.Used), _fontBytes);
        }
    }

    internal readonly record struct Statistics(long Registrations, long CacheHits, long Evictions, int Contexts, int ActiveContexts, long RetainedFontBytes);

    internal sealed class Lease(ParleyUnicodeContextPool2D owner, Entry entry) : IDisposable
    {
        private ParleyUnicodeContextPool2D? _owner = owner;
        private bool _discard;

        internal ParleyTextEngine2D Engine => entry.Engine;

        internal string Family => entry.Family;

        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Return(entry, _discard);

        internal void Discard() => _discard = true;
    }

    internal sealed class Entry(byte[] fontData, ParleyTextEngine2D engine, string family, bool retained)
    {
        internal byte[] FontData { get; } = fontData;

        internal ParleyTextEngine2D Engine { get; } = engine;

        internal string Family { get; } = family;

        internal bool Retained { get; } = retained;

        internal bool Used { get; set; }

        internal int Uses { get; set; }

        internal long LastUse { get; set; }
    }
}
