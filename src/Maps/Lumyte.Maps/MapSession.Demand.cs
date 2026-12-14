using Lumyte.Resources;
using Lumyte.Virtualization;

namespace Lumyte.Maps;

/// <summary>Computes bounded spatial demand independently from resource dispatch.</summary>
public sealed partial class MapSession
{
    private readonly bool _spatial;
    private readonly List<MapTileId> _visibleDemand = [];
    private readonly Dictionary<MapTileId, int> _demandCandidates = [];
    private readonly List<(double Distance, int X, int Y)> _prefetchCandidates = [];
    private bool _demandDirty = true;
    private ulong _useSequence;

    /// <summary>Initializes a new instance of the <see cref="MapSession"/> class over the bounded normalized XYZ demand universe.</summary>
    /// <param name="resources">Borrowed shared resource manager.</param>
    /// <param name="tiles">Immutable content and profile registration.</param>
    /// <param name="style">Matching immutable style.</param>
    /// <param name="options">Spatial and resource admission budgets.</param>
    public MapSession(ResourceManager resources, MapTileSet tiles, MapStyle style, MapSessionOptions options)
        : this(resources, tiles, style, options, [])
    {
        if (options.MaxResidentTiles is <= 0 or > 65536 || options.MaxPendingTiles > 65536
            || options.PrefetchRadius is < 0 or > 2 || options.MaxPrefetchTiles < 0
            || options.MaxPrefetchTiles > options.MaxPendingTiles || options.MaxFallbackDepth is < 0 or > 22)
        {
            throw new ArgumentException("Spatial count, prefetch or fallback limits are invalid.", nameof(options));
        }

        _spatial = true;
    }

    /// <summary>Gets a value indicating whether visible demand exceeds MaxPendingTiles; overflow displays background without partial selection.</summary>
    public bool IsDemandOverflow { get; private set; }

    /// <summary>Gets a value indicating whether current demand is waiting for resident capacity or maintenance.</summary>
    public bool IsCapacityBlocked { get; private set; }

    /// <summary>Gets the current bounded undispatched demand count.</summary>
    public int PendingTiles => _stopping ? 0 : _entries.Count(entry => !entry.Dispatched && !entry.Retiring
        && (_spatial ? entry.Wanted : !_options.SelectVisibleTiles || IsVisible(entry.Id)));

    /// <summary>Switches immutable spatial content without mixing old and new display data.</summary>
    /// <param name="tiles">New schema-compatible content registration.</param>
    public void SetTileSet(MapTileSet tiles)
    {
        Enter(true);
        try
        {
            ArgumentNullException.ThrowIfNull(tiles);
            if (!_spatial || tiles.SchemaId != _style.SchemaId || tiles.LoadProfile.MaxReservationBytesPerTile > _options.MaxResidentCpuBytes)
            {
                throw new ArgumentException("Content switching requires a compatible spatial session.", nameof(tiles));
            }

            if (!ReferenceEquals(_tiles, tiles))
            {
                _tiles = tiles;
                Camera = Camera.Normalize(tiles.MinZoom, tiles.MaxZoom);
                _demandDirty = true;
                Notify();
            }
        }
        finally
        {
            _entered = false;
        }
    }

    private static int CompareIds(MapTileId left, MapTileId right) => left.Zoom != right.Zoom ? left.Zoom.CompareTo(right.Zoom)
        : left.X != right.X ? left.X.CompareTo(right.X) : left.Y.CompareTo(right.Y);

    private bool IsCurrent(Entry entry) => ReferenceEquals(entry.Tiles, _tiles)
        || (entry.Tiles is { } tiles && tiles.Id == _tiles.Id
        && tiles.ContentVersion == _tiles.ContentVersion && tiles.SchemaId == _tiles.SchemaId
        && tiles.LoadProfile.Fingerprint == _tiles.LoadProfile.Fingerprint
        && entry.Id.Zoom >= _tiles.MinZoom && entry.Id.Zoom <= _tiles.MaxZoom
        && tiles.GetKey(entry.Id).Equals(_tiles.GetKey(entry.Id))
        && tiles.GetExpectedSourceRevision(entry.Id) == _tiles.GetExpectedSourceRevision(entry.Id));

    private List<MapTileId> SelectVisible(out bool overflow, List<MapTileId>? buffer = null)
    {
        overflow = false;
        List<MapTileId> result = buffer ?? [];
        result.Clear();
        if (_viewport.X <= 0 || _viewport.Y <= 0)
        {
            return result;
        }

        int zoom = SourceZoom;
        int count = 1 << zoom;
        (int first, int top, int columns, int rows) = MapTileLayout.Coverage(MapTileLayout.Viewport(Camera, _viewport, zoom, LabelVisibilityMargin), zoom);
        if ((long)columns * rows > _options.MaxPendingTiles)
        {
            overflow = true;
            return result;
        }

        result.EnsureCapacity(columns * rows);
        for (int column = 0; column < columns; column++)
        {
            for (int row = top; row < top + rows; row++)
            {
                result.Add(new(zoom, (first + column) % count, row));
            }
        }

        if (first + columns > count)
        {
            result.Sort(CompareIds);
        }

        return result;
    }

    // Fixed registrations only change their visibility on camera, style and viewport changes.
    // Resource publication changes the display revision but does not change the requested area.
    private void ReconcileFixedDemand()
    {
        _virtualPrefetch.Clear();
        _prefetchCandidates.Clear();
        int zoom = SourceZoom;
        VirtualBounds visible = MapTileLayout.Viewport(Camera, _viewport, zoom, LabelVisibilityMargin);
        bool prefetch = _options.VirtualizeDrawingContent && _options.MaxPrefetchTiles > 0 && _options.PrefetchRadius > 0;
        VirtualBounds preload = prefetch ? visible.Inflate(_options.PrefetchRadius, _options.PrefetchRadius) : default;
        foreach (Entry entry in _entries)
        {
            MapTileId id = entry.Id;
            if (id.Zoom != zoom || _viewport.X <= 0 || _viewport.Y <= 0)
            {
                entry.Wanted = false;
                continue;
            }

            VirtualBounds bounds = MapTileLayout.TileBounds(id, visible, zoom);
            entry.Wanted = bounds.Intersects(visible);
            if (prefetch && !entry.Wanted && bounds.Intersects(preload))
            {
                _prefetchCandidates.Add((DistanceToCamera(id), id.X, id.Y));
            }
        }

        // Input is already in XYZ order. Break distance ties in that same order when capped.
        int limit = Math.Min(_options.MaxPrefetchTiles, _prefetchCandidates.Count);
        if (limit < _prefetchCandidates.Count)
        {
            _prefetchCandidates.Sort();
        }

        for (int i = 0; i < limit; i++)
        {
            (_, int x, int y) = _prefetchCandidates[i];
            _virtualPrefetch.Add(new(zoom, x, y));
        }

        _demandDirty = false;
    }

    private void ReconcileDemand()
    {
        _demandDirty = false;
        List<MapTileId> visible = SelectVisible(out bool overflow, _visibleDemand);
        IsDemandOverflow = overflow;
        Dictionary<MapTileId, int> candidates = _demandCandidates;
        candidates.Clear();
        foreach (MapTileId id in visible)
        {
            candidates.Add(id, 0);
        }

        int fallbackCapacity = _options.MaxPendingTiles - candidates.Count;
        if (!HasTileViewport && fallbackCapacity > 0 && _options.MaxFallbackDepth > 0)
        {
            var parents = new SortedSet<(double Distance, int Zoom, int X, int Y)>();
            foreach (MapTileId id in visible)
            {
                if (FindCurrentEntry(id) is { Lease: not null, Retiring: false })
                {
                    continue;
                }

                MapTileId parent = id;
                for (int level = 0; level < _options.MaxFallbackDepth && parent.Zoom > _tiles.MinZoom; level++)
                {
                    parent = new(parent.Zoom - 1, parent.X / 2, parent.Y / 2);
                    parents.Add((DistanceToCamera(parent), parent.Zoom, parent.X, parent.Y));
                    if (parents.Count > fallbackCapacity)
                    {
                        parents.Remove(parents.Max);
                    }
                }
            }

            foreach ((double _, int zoom, int x, int y) in parents)
            {
                candidates.Add(new(zoom, x, y), 1);
            }
        }

        _virtualPrefetch.Clear();
        if (_options.MaxPrefetchTiles > 0 && _options.PrefetchRadius > 0 && candidates.Count < _options.MaxPendingTiles)
        {
            var prefetch = new SortedSet<(double Distance, int X, int Y)>();
            foreach (MapTileId id in visible)
            {
                int count = 1 << id.Zoom;
                for (int dy = -_options.PrefetchRadius; dy <= _options.PrefetchRadius; dy++)
                {
                    for (int dx = -_options.PrefetchRadius; dx <= _options.PrefetchRadius; dx++)
                    {
                        int row = id.Y + dy;
                        if (row >= 0 && row < count)
                        {
                            MapTileId neighbor = new(id.Zoom, (id.X + dx + count) % count, row);
                            if (!candidates.ContainsKey(neighbor))
                            {
                                prefetch.Add((DistanceToCamera(neighbor), neighbor.X, neighbor.Y));
                                if (prefetch.Count > _options.MaxPrefetchTiles)
                                {
                                    prefetch.Remove(prefetch.Max);
                                }
                            }
                        }
                    }
                }
            }

            foreach ((double _, int x, int y) in prefetch)
            {
                if (candidates.Count == _options.MaxPendingTiles)
                {
                    break;
                }

                var id = new MapTileId(SourceZoom, x, y);
                candidates.Add(id, 2);
                if (HasTileViewport || _options.VirtualizeDrawingContent)
                {
                    _virtualPrefetch.Add(id);
                }
            }
        }

        foreach (Entry entry in _entries)
        {
            entry.Wanted = false;
        }

        _entries.RemoveAll(OutsideDemand);
        foreach ((MapTileId id, int priority) in candidates)
        {
            Entry? entry = FindCurrentEntry(id);
            if (entry is null)
            {
                // Retiring ledgers remain charged; wait for their maintenance before growing metadata.
                if (_entries.Count >= _options.MaxPendingTiles + _options.MaxResidentTiles + Math.Min(_options.MaxInFlightTiles, _options.MaxPendingTiles))
                {
                    IsCapacityBlocked = true;
                    _demandDirty = true;
                    continue;
                }

                entry = new(id) { Tiles = _tiles };
                _entries.Add(entry);
            }

            entry.Wanted = true;
            entry.Priority = priority;
            entry.Distance = DistanceToCamera(id);
            if (priority < 2 && entry.Lease is not null)
            {
                entry.LastUse = ++_useSequence;
            }
        }

        _entries.Sort((left, right) => CompareIds(left.Id, right.Id));
    }

    private bool OutsideDemand(Entry entry) => entry.Operation is null && entry.Lease is null && !entry.Retiring
        && (!IsCurrent(entry) || !_demandCandidates.ContainsKey(entry.Id));

    private Entry? FindCurrentEntry(MapTileId id)
    {
        foreach (Entry entry in _entries)
        {
            if (id == entry.Id && IsCurrent(entry))
            {
                return entry;
            }
        }

        return null;
    }

    private double DistanceToCamera(MapTileId id)
    {
        (double x, double y) = _cameraCenter;
        double count = 1 << id.Zoom;
        double dx = ((id.X + 0.5) / count) - x;
        dx -= Math.Round(dx);
        double dy = ((id.Y + 0.5) / count) - y;
        return (dx * dx) + (dy * dy);
    }
}
