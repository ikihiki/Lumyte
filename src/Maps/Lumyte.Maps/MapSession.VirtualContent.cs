using Lumyte.Graphics.Drawing2D;
using Lumyte.Virtualization;

namespace Lumyte.Maps;

/// <summary>Adapts adopted map tiles to reusable viewport-driven CPU drawing content.</summary>
public sealed partial class MapSession
{
    private readonly HashSet<MapTileId> _virtualPrefetch = [];
    private MapVirtualLayout? _virtualLayout;
    private VirtualViewport<DrawingKey, CachedDrawing>? _virtualContents;
    private ulong _virtualObservedRevision = ulong.MaxValue;
    private (long Publications, int Failed, int Limited) _virtualAvailability;

    /// <summary>Gets the number of content builds started by the virtual viewport.</summary>
    public long VirtualContentBuilds => _virtualContents?.Builds ?? 0;

    /// <summary>Gets successful reused virtual content lookups.</summary>
    public long VirtualContentHits => _virtualContents?.CacheHits ?? 0;

    /// <summary>Gets the number of content cache retirements.</summary>
    public long VirtualContentEvictions => _virtualContents?.Evictions ?? 0;

    /// <summary>Gets the number of current nearby tile acquisition candidates.</summary>
    public int VirtualPrefetchTiles => _virtualPrefetch.Count;

    /// <summary>Gets visible virtual definitions waiting for preparation.</summary>
    public int VirtualPendingContents => _virtualContents?.Count(VirtualItemState.Pending, visibleOnly: true) ?? 0;

    /// <summary>Gets visible definitions with a terminal preparation error.</summary>
    public int VirtualFailedContents => _virtualContents?.Count(VirtualItemState.Failed, visibleOnly: true) ?? 0;

    /// <summary>Gets visible definitions rejected by the preparation budget.</summary>
    public int VirtualBudgetLimitedContents => _virtualContents?.Count(VirtualItemState.BudgetLimited, visibleOnly: true) ?? 0;

    private bool UsesVirtualContent => _options.VirtualizeDrawingContent && (_spatial || _options.SelectVisibleTiles)
        && _options.MaxRetainedDrawingCpuBytes >= 8192;

    private long LegacyDrawingLimit => UsesVirtualContent ? _options.MaxRetainedDrawingCpuBytes / 4 : _options.MaxRetainedDrawingCpuBytes;

    private VirtualView CurrentVirtualView()
    {
        (double x, double y) = Camera.Project();
        double world = 512 * Math.Pow(2, Camera.Zoom);
        double margin = LabelVisibilityMargin;
        var visible = new VirtualBounds(
            x - (((_viewport.X / 2.0) + margin) / world),
            y - (((_viewport.Y / 2.0) + margin) / world),
            (_viewport.X + (2 * margin)) / world,
            (_viewport.Y + (2 * margin)) / world);
        double tile = 1.0 / (1 << SourceZoom);
        VirtualBounds preload = visible.Inflate(tile * _options.PrefetchRadius, tile * _options.PrefetchRadius);
        return new(visible, preload, preload.Inflate(tile, tile));
    }

    private VirtualBounds VirtualTileBounds(MapTileId id)
    {
        (double x, _) = Camera.Project();
        double size = 1.0 / (1 << id.Zoom);
        double left = id.X * size;
        left += Math.Round(x - (left + (size / 2)));
        return new(left, id.Y * size, size, size);
    }

    private void AdvanceVirtualContent()
    {
        if (!UsesVirtualContent || _stopping || _viewport.X <= 0 || _viewport.Y <= 0)
        {
            if (_stopping)
            {
                _virtualContents?.Dispose();
            }

            return;
        }

        if (_virtualContents is null)
        {
            _virtualLayout = new();
            var options = new VirtualCacheOptions
            {
                MaxCpuBytes = _options.MaxRetainedDrawingCpuBytes - LegacyDrawingLimit,
                MaxEntries = Math.Clamp(_options.MaxResidentTiles * Math.Max(1, _style.Layers.Count), 64, 65536),
                MaxConcurrentBuilds = Math.Min(2, _options.MaxInFlightTiles),
            };
            _virtualContents = new(_virtualLayout, new MapVirtualSource(this), options, new MapVirtualAccounting());
            _virtualContents.Changed += OnVirtualContentChanged;
        }

        if (_virtualObservedRevision != DisplayRevision)
        {
            VirtualView view = CurrentVirtualView();
            _virtualPrefetch.Clear();
            foreach (Entry entry in _entries.Where(entry => !entry.Retiring && entry.Id.Zoom == SourceZoom && !IsVisible(entry.Id)
                && VirtualTileBounds(entry.Id).Intersects(view.Preload)).OrderBy(entry => DistanceToCamera(entry.Id)).Take(_options.MaxPrefetchTiles))
            {
                _virtualPrefetch.Add(entry.Id);
            }

            var items = new List<VirtualItem<DrawingKey>>();
            var sources = new Dictionary<DrawingKey, (Entry Entry, MapStyleLayer Paint)>();
            long order = 0;
            foreach (MapStyleLayer paint in _style.Layers)
            {
                if (!DrawingPass(paint, out PassKey pass))
                {
                    continue;
                }

                foreach (Entry entry in _entries)
                {
                    if (entry.Lease is null || entry.Retiring || (_spatial && !IsCurrent(entry)))
                    {
                        continue;
                    }

                    var key = new DrawingKey(entry.Lease.Value, pass, 0, default);
                    if (sources.TryAdd(key, (entry, paint)) && entry.Id.Zoom <= SourceZoom && entry.Id.Zoom >= SourceZoom - _options.MaxFallbackDepth
                        && (paint.Rule is not { } rule || (Camera.Zoom >= rule.MinZoom && Camera.Zoom < rule.MaxZoom)))
                    {
                        items.Add(new(key, 0, VirtualTileBounds(entry.Id), order++));
                    }
                }
            }

            // Drop keys tied to released tile generations before their resource ownership is returned.
            foreach (DrawingKey obsolete in _virtualLayout!.Sources.Keys.Except(sources.Keys).ToArray())
            {
                _virtualContents.Remove(obsolete);
            }

            _virtualLayout.Set(items, sources);
            _virtualContents.Update(view);
            _virtualObservedRevision = DisplayRevision;
        }

        _virtualContents.AdvanceAsync(TimeSpan.FromMilliseconds(2)).GetAwaiter().GetResult();
    }

    private void OnVirtualContentChanged()
    {
        (long Publications, int Failed, int Limited) availability = (_virtualContents!.Publications, VirtualFailedContents, VirtualBudgetLimitedContents);
        if (_virtualAvailability == availability)
        {
            return;
        }

        _virtualAvailability = availability;
        if (VirtualFailedContents > 0)
        {
            using VirtualVisibleSnapshot<DrawingKey, CachedDrawing> visible = _virtualContents.AcquireVisible();
            DrawingBuildError = visible.Items.FirstOrDefault(item => item.State == VirtualItemState.Failed)?.Error ?? DrawingBuildError;
        }

        Notify();
        _virtualObservedRevision = DisplayRevision;
    }

    private void ClearVirtualContent(Entry entry)
    {
        if (_virtualLayout is not null && entry.Lease is not null)
        {
            foreach (DrawingKey key in _virtualLayout.Sources.Keys.Where(key => ReferenceEquals(key.Source, entry.Lease.Value)).ToArray())
            {
                _virtualContents!.Remove(key);
            }
        }

        _virtualObservedRevision = ulong.MaxValue;
    }

    private bool TryGetDrawing(DrawingKey key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CachedDrawing? drawing)
    {
        if (_virtualContents is not null && _virtualContents.TryGetReady(key, out drawing))
        {
            return drawing is not null;
        }

        return _drawingContents.TryGetValue(key, out drawing);
    }

    private sealed class MapVirtualLayout : IVirtualLayout<DrawingKey>
    {
        private IReadOnlyList<VirtualItem<DrawingKey>> _items = [];

        public long Generation { get; private set; }

        internal Dictionary<DrawingKey, (Entry Entry, MapStyleLayer Paint)> Sources { get; private set; } = [];

        public VirtualQueryPage<DrawingKey> Query(VirtualBounds bounds, int maximumItems, object? continuation)
        {
            int index = continuation is int next ? next : 0;
            var items = new List<VirtualItem<DrawingKey>>(maximumItems);
            while (index < _items.Count && items.Count < maximumItems)
            {
                VirtualItem<DrawingKey> item = _items[index++];
                if (item.Bounds.Intersects(bounds))
                {
                    items.Add(item);
                }
            }

            return new(items, index < _items.Count ? index : null);
        }

        internal void Set(IReadOnlyList<VirtualItem<DrawingKey>> items, Dictionary<DrawingKey, (Entry Entry, MapStyleLayer Paint)> sources)
        {
            _items = items;
            Sources = sources;
            Generation++;
        }
    }

    private sealed class MapVirtualSource(MapSession session) : IVirtualContentSource<DrawingKey, CachedDrawing>
    {
        public long EstimateCpuBytes(VirtualItem<DrawingKey> item)
        {
            (Entry entry, MapStyleLayer paint) = session._virtualLayout!.Sources[item.Key];
            long bytes = 65536;
            foreach (MapTileLayer layer in entry.Lease!.Value.Layers)
            {
                if (layer.Name == paint.SourceLayer)
                {
                    foreach (MapTileFeature feature in layer.Features)
                    {
                        if ((paint.Rule is null || paint.Rule.Matches(feature, session.Camera.Zoom))
                            && (paint.Stroke is null ? feature.GeometryType == MapGeometryType.Polygon
                                : feature.GeometryType == MapGeometryType.LineString || (feature.GeometryType == MapGeometryType.Polygon && paint.Rule?.GeometryType == MapGeometryType.Polygon)))
                        {
                            bytes += 4096 + (feature.Paths.Sum(path => (long)path.Points.Length + 1) * 512);
                        }
                    }
                }
            }

            return Math.Min(bytes, Math.Min(16 * 1024 * 1024, session._options.MaxRetainedDrawingCpuBytes - session.LegacyDrawingLimit));
        }

        public async ValueTask<VirtualContent<CachedDrawing>> PrepareAsync(VirtualItem<DrawingKey> item, VirtualBuildContext context, CancellationToken cancellationToken)
        {
            (Entry entry, MapStyleLayer paint) = session._virtualLayout!.Sources[item.Key];
            var paths = new Dictionary<MapTileFeature, Path2D>(ReferenceEqualityComparer.Instance);
            PrecomputedDrawingContent2D? reusable = null;
            foreach (DrawingKey key in session._virtualLayout.Sources.Keys.Where(key => ReferenceEquals(key.Source, item.Key.Source)))
            {
                if (session.TryGetDrawing(key, out CachedDrawing? cached) && cached?.Paths is { } shared)
                {
                    foreach ((MapTileFeature feature, Path2D path) in shared)
                    {
                        paths.TryAdd(feature, path);
                    }

                    if (key.Pass.Layer == item.Key.Pass.Layer)
                    {
                        reusable = cached.Content;
                    }
                }
            }

            using var build = new DrawingBuild(item.Key, context.ReservationBytes, entry, entry.Reference!.Pin(), paint, null, null, paths, reusable, session.Camera.Zoom);
            await session._resources.ExecuteCpuWorkAsync<MapTileContent>(build, cancellationToken).ConfigureAwait(false);
            CachedDrawing result = build.Result ?? throw new InvalidOperationException("Content work completed without a result.");
            long bytes = DrawingContentCompiler2D.EstimateRetainedCpuBytes(result.Definitions().ToArray()) + result.ContainerBytes;
            return new(result, bytes);
        }
    }

    private sealed class MapVirtualAccounting : IVirtualContentAccounting<CachedDrawing>
    {
        private readonly DrawingContentMemoryTracker2D _memory = new();
        private long _containers;

        public long CpuBytes => _memory.EstimatedCpuBytes + _containers;

        public void Add(CachedDrawing value)
        {
            foreach (PrecomputedDrawingContent2D content in value.Definitions())
            {
                _memory.Add(content);
            }

            _containers += value.ContainerBytes;
        }

        public void Remove(CachedDrawing value)
        {
            foreach (PrecomputedDrawingContent2D content in value.Definitions())
            {
                _memory.Remove(content);
            }

            _containers -= value.ContainerBytes;
        }
    }
}
