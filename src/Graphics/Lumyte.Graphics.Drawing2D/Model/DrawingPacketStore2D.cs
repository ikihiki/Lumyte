using System.Runtime.CompilerServices;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Owns immutable reusable command packets and leases on their external resources.</summary>
public sealed class DrawingPacketStore2D : IDisposable
{
    private static readonly object _identityGate = new();
    private static readonly ConditionalWeakTable<DrawList2D, Entry> _contents = new();
    private static ulong _identity;
    private readonly object _gate = new();
    private readonly Dictionary<DrawingPacketId2D, Entry> _entries = [];
    private bool _disposed;

    /// <summary>Registers an immutable command snapshot and retains its child packets and resources.</summary>
    /// <param name="content">The ordinary reusable recording.</param>
    /// <param name="resources">Optional immutable external allocation lease.</param>
    /// <returns>A unique nonzero identity; duplicate contents receive independent identities.</returns>
    public DrawingPacketId2D Create(DrawList2D content, IDrawingResourceLeaseSource2D? resources = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            IDisposable children = Retain([content]);
            IDisposable? external = null;
            try
            {
                external = resources?.Retain();
                DrawingPacketId2D id;
                lock (_identityGate)
                {
                    if (_identity == ulong.MaxValue)
                    {
                        throw new InvalidOperationException("Drawing packet identities are exhausted.");
                    }

                    id = new(++_identity);
                }

                var wrapper = new DrawList2D(content.DirectCommands.Select(command => command with { State = command.State with { PreparationGroup = command.State.PreparationGroup ?? id } })) { RetainedResourceSources = [content] };
                var entry = new Entry(wrapper, children, external);
                _contents.Add(wrapper, entry);
                _entries.Add(id, entry);
                return id;
            }
            catch
            {
                external?.Dispose();
                children.Dispose();
                throw;
            }
        }
    }

    /// <summary>Closes new references to a packet; existing consumers retain its resources.</summary>
    /// <param name="id">An active identity belonging to this store.</param>
    public void Release(DrawingPacketId2D id)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_entries.Remove(id, out Entry? entry))
            {
                throw new ArgumentException("Unknown or retired drawing packet.", nameof(id));
            }

            entry.Release();
        }
    }

    /// <summary>Closes registration and releases store ownership without waiting for GPU work.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (Entry entry in _entries.Values)
            {
                entry.Release();
            }

            _entries.Clear();
        }
    }

    internal static IDisposable Retain(IEnumerable<DrawList2D> contents)
    {
        var leases = new List<IDisposable>();
        try
        {
            foreach (DrawList2D content in DrawingContentGraph2D.Sources(contents))
            {
                if (_contents.TryGetValue(content, out Entry? entry))
                {
                    leases.Add(entry.Retain());
                }
            }

            return new Leases(leases);
        }
        catch
        {
            new Leases(leases).Dispose();
            throw;
        }
    }

    internal PrecomputedDrawingContent2D Resolve(DrawingPacketId2D id)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _entries.TryGetValue(id, out Entry? entry) ? entry.Prepared : throw new ArgumentException("Unknown or retired drawing packet.", nameof(id));
        }
    }

    private sealed class Entry(DrawList2D content, IDisposable children, IDisposable? resources)
    {
        private readonly object _gate = new();
        private readonly Lazy<PrecomputedDrawingContent2D> _prepared = new(() => DrawingContentCompiler2D.Precompute(content, new() { AllowDeferredGeometry = true }));
        private int _references = 1;

        internal DrawList2D Content { get; } = content;

        internal PrecomputedDrawingContent2D Prepared => _prepared.Value;

        internal IDisposable Retain()
        {
            lock (_gate)
            {
                if (_references == 0)
                {
                    throw new InvalidOperationException("A retired packet's resources are no longer available.");
                }

                _references++;
                return new Lease(this);
            }
        }

        internal void Release()
        {
            bool retire;
            lock (_gate)
            {
                retire = --_references == 0;
            }

            if (retire)
            {
                resources?.Dispose();
                children.Dispose();
            }
        }
    }

    private sealed class Lease(Entry entry) : IDisposable
    {
        private Entry? _entry = entry;

        public void Dispose() => Interlocked.Exchange(ref _entry, null)?.Release();
    }

    private sealed class Leases(List<IDisposable> leases) : IDisposable
    {
        private List<IDisposable>? _leases = leases;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _leases, null) is { } current)
            {
                foreach (IDisposable lease in current)
                {
                    lease.Dispose();
                }
            }
        }
    }
}
