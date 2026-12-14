using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Resources;
using Lumyte.Virtualization;

namespace Lumyte.Maps;

/// <summary>Prepares tile-local commands and images for one set of drawing dependencies.</summary>
public sealed partial class MapTileViewport
{
    // Translations only change demand and placement. All other drawing dependencies are
    // immutable for the lifetime of this generation, apart from individual lease revisions.
    private sealed class Generation : IVirtualContentSource<MapTileId, Commands>, IDisposable
    {
        private readonly MapTileViewport _owner;
        private readonly VirtualScroll<MapTileId, Commands, TileImage> _scroll;
        private readonly SemaphoreSlim _atlasAccess = new(1, 1);
        private readonly uint _pixels;
        private readonly int _columns;
        private readonly int _rows;
        private readonly View _settings;
        private readonly MapStyle _style;
        private readonly List<(MapTileId Id, TileImage Image)> _ready = [];
        private readonly MapStyle? _overlay;
        private readonly Generation? _geometry;
        private readonly Dictionary<MapTileId, TileImage>? _bases;
        private readonly List<(MapTileId Id, TileImage Image)>? _visibleBases;
        private int _retiredBases;
        private bool _previewFinished;
        private View _view;
        private MapTileLayout? _layout;
        private ulong? _observed;
        private MapTileId _rendering;
        private Task? _stop;
        private MapTileFrame.TileStatistics? _statistics;

        internal Generation(MapTileViewport owner, View settings, bool initial, Generation? geometrySource)
        {
            _owner = owner;
            _settings = settings;
            _style = settings.Style;
            if (initial && (owner._options.SeparateInitialLabels || owner._options.CompositeInitialLabels) && _style.Background.A == 1)
            {
                MapStyleLayer[] geometry = _style.Layers.TakeWhile(layer => layer.Label is null).ToArray();
                MapStyleLayer[] labels = _style.Layers.Skip(geometry.Length).ToArray();
                if (geometry.Length > 0 && labels.Length > 0 && labels.All(layer => layer.Label is not null && layer.LayerBlend == CompositeMode2D.SrcOver))
                {
                    _overlay = new(_style.SchemaId, _style.Version, default, labels);
                    _style = new(_style.SchemaId, _style.Version, _style.Background, geometry);
                }
            }
            else if (initial && owner._options.PreviewGeometry is { } preview && _style.Background.A == 1 && _style.Layers.Any(layer => layer.Label is not null))
            {
                MapStyleLayer[] layers = _style.Layers.Where(layer => layer.Label is null && preview(layer)).ToArray();
                if (layers.Length > 0)
                {
                    _style = new(_style.SchemaId, _style.Version, _style.Background, layers);
                }
            }

            _pixels = checked((uint)Math.Ceiling(settings.Edge * settings.Scale));
            (_columns, _rows) = settings.RingSize(owner._ranges);
            var options = new VirtualCacheOptions
            {
                MaxCpuBytes = owner._options.MaxCommandBytes,
                MaxConcurrentBuilds = owner._options.MaxConcurrentBuilds,
                MaxEntries = checked(_columns * _rows * 2),
            };

            // StopAsync has released the previous commands and source pins. Keep its ring
            // alive for the overlays, charging both sets of textures to the same budget.
            _geometry = geometrySource;
            if (_geometry is not null)
            {
                _bases = _geometry._ready.ToDictionary(pair => pair.Id, pair => pair.Image);
                _visibleBases = new(_bases.Count);
            }

            _scroll = new(this, options, _columns, _rows, owner._options.MaxImageBytes - GeometryBytes, RenderAsync);
        }

        internal MapTileFrame Frame { get; private set; } = new();

        internal int ReadyCount => _ready.Count;

        private bool IsPreview => !ReferenceEquals(_style, _settings.Style);

        private long TileBytes => checked((long)_pixels * _pixels * (_settings.Format == TextureFormat.Rgba16Float ? 8 : 4));

        private long GeometryBytes => (_geometry?._scroll.ResultBytes ?? 0) - (_retiredBases * TileBytes);

        private int Pending => _scroll.ActiveBuilds + (_scroll.IsRendering ? 1 : 0);

        long IVirtualContentSource<MapTileId, Commands>.EstimateCpuBytes(VirtualItem<MapTileId> item)
            => _owner._map.EstimateDrawingTileBytes(item.Key, _owner._options);

        ValueTask<VirtualContent<Commands>> IVirtualContentSource<MapTileId, Commands>.PrepareAsync(VirtualItem<MapTileId> item, VirtualBuildContext context, CancellationToken cancellationToken)
        {
            ResourceLease<MapTileContent>? lease = _owner._map.PinDrawingTile(item.Key);
            if (lease is null || unchecked((long)lease.Revision) != item.Revision)
            {
                lease?.Dispose();
                throw new InvalidOperationException("The requested source tile is no longer current.");
            }

            // The worker must run to return the pin even if cancellation wins before it starts.
            return new(Task.Run(() => PrepareAsync(item.Key, lease, context, cancellationToken)));
        }

        public void Dispose()
        {
            // Called only after StopAsync completes, including on a zoom transition.
            _scroll.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _atlasAccess.Dispose();
            _geometry?.Dispose();
        }

        internal bool CanOverlay(View view)
            => _overlay is not null && _previewFinished && _view == view && ReadyCount == Frame.VisibleCount
                && _scroll.ResultBytes <= _owner._options.MaxImageBytes / 2;

        internal Task StopAsync() => _stop ??= _scroll.StopAsync();

        internal MapTileState GetState(MapTileId id, out Exception? error)
        {
            error = null;
            if (_stop is not null)
            {
                return MapTileState.Preparing;
            }

            error = _scroll.GetError(id);
            return _scroll.GetState(id) switch
            {
                VirtualItemState.Ready when !IsPreview => MapTileState.Ready,
                VirtualItemState.Failed => MapTileState.Failed,
                VirtualItemState.BudgetLimited => MapTileState.BudgetLimited,
                _ when _scroll.IsRendering && id == _rendering => MapTileState.Rendering,
                _ => MapTileState.Preparing,
            };
        }

        internal void Retry(MapTileId id)
        {
            if (_stop is null)
            {
                _scroll.Retry(id);
                _observed = null;
            }
        }

        internal bool CanReuse(View view) => ReferenceEquals(view.Tiles, _settings.Tiles) && ReferenceEquals(view.Style, _settings.Style);

        internal bool Matches(View view)
        {
            (int columns, int rows) = view.RingSize(_owner._ranges);
            return !_previewFinished && (!IsPreview || _overlay is not null || view.Camera == _settings.Camera)
                && _stop is null && CanReuse(view) && view.Camera.Zoom == _settings.Camera.Zoom && view.Zoom == _settings.Zoom
                && view.Scale == _settings.Scale && view.Format == _settings.Format && columns <= _columns && rows <= _rows;
        }

        internal MapTileFrame Advance(View view, Generation? fallback)
        {
            if (_observed != _owner._map.DisplayRevision)
            {
                _layout = _owner._map.GetTileLayout(_owner._ranges, _layout, includePrefetch: !IsPreview);
                _scroll.Update(_layout.View, _layout.Requests);
                _observed = _owner._map.DisplayRevision;
            }
            else if (_view == view && _scroll.OutstandingCount == 0 && Pending == 0)
            {
                return Frame;
            }

            _view = view;
            _scroll.Advance(_owner._options.AdvanceBudget);
            _ready.Clear();
            _visibleBases?.Clear();
            Exception? error = _layout!.Error;
            int labels = 0, regions = 0, limited = 0, composited = 0;
            IReadOnlyList<VirtualScrollItem<MapTileId>> visible = _scroll.Visible;
            for (int i = 0; i < visible.Count; i++)
            {
                VirtualScrollItem<MapTileId> request = visible[i];
                TileImage? geometry = GeometryFor(request.Item.Key, request.Item.Revision);
                if (_scroll.TryGetResult(request, out TileImage? result))
                {
                    if (result.Composited)
                    {
                        composited++;
                        if (geometry is not null)
                        {
                            // An evicted composite must be rebuilt from the full style. Do not
                            // reuse label-only commands after retiring their source texture.
                            _scroll.DiscardCommands(request.Item.Key);
                            geometry.Dispose();
                            _retiredBases++;
                            geometry = null;
                        }
                    }

                    _ready.Add((request.Item.Key, result));
                    labels += result.Labels;
                    regions += result.Regions;
                }
                else
                {
                    error ??= _scroll.GetError(request.Item.Key);
                    if (_scroll.GetState(request.Item.Key) == VirtualItemState.BudgetLimited)
                    {
                        limited++;
                    }
                }

                if (geometry is not null)
                {
                    _visibleBases!.Add((request.Item.Key, geometry));
                }
            }

            bool complete = error is null && ReadyCount == _layout.VisibleCount;

            // A translation can still reuse the same geometry. Bound this phase to one
            // screen of work so a continuous drag cannot postpone labels indefinitely.
            // Renders includes the in-flight tile, so allow the last image to finish.
            _previewFinished = IsPreview && (complete || error is not null || limited > 0
                || (ReadyCount > 0 && ReadyCount == visible.Count) || (_overlay is not null && _scroll.Renders > _layout.VisibleCount));
            MapTileFrame.TileStatistics? stats = Volatile.Read(ref _statistics);
            Frame = new()
            {
                Images = Placements(view, complete ? null : fallback),
                VisibleCount = _layout.VisibleCount,
                ReadyCount = ReadyCount,
                BudgetLimitedCount = limited,
                IsComplete = complete && !IsPreview,
                IsPreview = IsPreview,
                Error = error,
                Labels = labels,
                Regions = regions,
                Pending = Pending,
                CommandBuilds = _scroll.CommandBuilds,
                VisibleRenders = _scroll.VisibleRenders,
                Renders = _scroll.Renders,
                RetainedCount = _scroll.ResultCount + (_geometry?._scroll.ResultCount ?? 0) - _retiredBases,
                ImageBytes = _scroll.ResultBytes + GeometryBytes,
                ReusedGeometryCount = _visibleBases?.Count ?? 0,
                CompositedCount = composited,
                CommandBytes = _scroll.CommandBytes,
                ReservedBytes = _scroll.ReservedBytes,
                Preparation = stats,
            };
            return Frame;
        }

        internal ReadOnlyMemory<DrawingImagePlacement2D> Placements(View view, Generation? fallback = null)
        {
            // Presentation borrows the memory until the next advance. Clear the old
            // references before reusing capacity, including when the new view is smaller.
            ArrayBufferWriter<DrawingImagePlacement2D> images = _owner._placements;
            images.Clear();
            fallback?.AppendPlacements(view, images);
            AppendPlacements(view, images);
            return images.WrittenMemory;
        }

        private TileImage? GeometryFor(MapTileId id, long revision)
            => _bases is not null && _bases.TryGetValue(id, out TileImage? image) && image.Revision == revision && !image.IsRetired ? image : null;

        private void AppendPlacements(View view, ArrayBufferWriter<DrawingImagePlacement2D> images)
        {
            if (!CanReuse(view) || view.Size.X <= 0 || view.Size.Y <= 0)
            {
                return;
            }

            int zoom = _settings.Zoom;
            int count = 1 << zoom;
            VirtualBounds visible = MapTileLayout.Viewport(view.Camera, view.Size, zoom);
            double edge = MapTileLayout.Edge(view.Camera.Zoom, zoom) * view.Scale;
            Vector2 origin = view.Offset * view.Scale;
            Vector2 size = view.Size * view.Scale;
            var clip = new Rect2D(origin.X, origin.Y, size.X, size.Y);
            if (_visibleBases is not null)
            {
                Append(_visibleBases);
            }

            Append(_ready);

            void Append(List<(MapTileId Id, TileImage Image)> tiles)
            {
                foreach ((MapTileId id, TileImage image) in tiles)
                {
                    if (id.Y >= visible.Y + visible.Height || id.Y + 1 <= visible.Y)
                    {
                        continue;
                    }

                    // One normalized tile may appear in several visible copies of the world.
                    double first = Math.Floor((visible.X - id.X - 1) / count) + 1;
                    int copies = checked((int)(Math.Ceiling((visible.X + visible.Width - id.X) / count) - first));
                    if (copies <= 0)
                    {
                        continue;
                    }

                    Span<DrawingImagePlacement2D> placements = images.GetSpan(copies);
                    for (int i = 0; i < copies; i++)
                    {
                        double left = origin.X + ((id.X + ((first + i) * count) - visible.X) * edge);
                        double top = origin.Y + ((id.Y - visible.Y) * edge);
                        if (edge == image.Texture.Width)
                        {
                            left = Math.Ceiling(left - 0.5);
                            top = Math.Ceiling(top - 0.5);
                        }

                        placements[i] = new(image.Texture, new((float)left, (float)top, (float)edge, (float)edge), clip);
                    }

                    images.Advance(copies);
                }
            }
        }

        private async Task<VirtualContent<Commands>> PrepareAsync(MapTileId id, ResourceLease<MapTileContent> lease, VirtualBuildContext reservation, CancellationToken token)
        {
            using (lease)
            {
                long start = Stopwatch.GetTimestamp();
                token.ThrowIfCancellationRequested();
                MapStyle template = GeometryFor(id, unchecked((long)lease.Revision)) is not null ? _geometry!._overlay! : _style;
                MapStyle style = template.PrepareTile(lease.Value, token);
                long styled = Stopwatch.GetTimestamp();
                await _atlasAccess.WaitAsync(token).ConfigureAwait(false);
                long acquired = Stopwatch.GetTimestamp();
                try
                {
                    (DrawingScene2D scene, int labels, long bytes) = await MapSession.RecordDrawingTileAsync(
                        id,
                        lease.Value,
                        style,
                        _settings.Camera.Zoom,
                        _settings.Scale,
                        _owner._text,
                        token,
                        reservation,
                        _owner._options.MaxTileCommandBytes,
                        _owner._options.MaxLabelsPerTile).ConfigureAwait(false);
                    try
                    {
                        scene.SetTransform(scene.Root, Matrix3x2.CreateScale((float)(_pixels / _settings.Edge)));
                        Volatile.Write(ref _statistics, new(id, _owner._text.Statistics, Stopwatch.GetElapsedTime(start).TotalMilliseconds, Stopwatch.GetElapsedTime(start, styled).TotalMilliseconds, Stopwatch.GetElapsedTime(styled, acquired).TotalMilliseconds));
                        return new(new(scene, labels), bytes, scene);
                    }
                    catch
                    {
                        scene.Dispose();
                        throw;
                    }
                }
                finally
                {
                    _atlasAccess.Release();
                }
            }
        }

        private ValueTask<(TileImage Result, long Bytes)> RenderAsync(VirtualItem<MapTileId> item, Commands commands, CancellationToken token)
        {
            _rendering = item.Key;
            return new(Task.Run(async () =>
            {
                await _atlasAccess.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    TextureFormat format = _settings.Format;
                    TileImage? geometry = _owner._options.CompositeInitialLabels ? GeometryFor(item.Key, item.Revision) : null;
                    int remaining = 0;
                    Task AdmitRegionAsync(CancellationToken cancellation)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (remaining == 0)
                        {
                            remaining = _owner._options.MaxRegionsPerFrame - 1;
                            return _owner.WaitForFrameAsync(cancellation);
                        }

                        remaining--;
                        return Task.CompletedTask;
                    }

                    if (geometry is not null && _owner._rasterizer is IDrawingTileCompositor2D compositor)
                    {
                        (IGraphicsTexture merged, int passes) = await compositor.RenderOverAsync(commands.Scene, geometry.Texture, format, AdmitRegionAsync, token).ConfigureAwait(false);
                        return (new TileImage(merged, commands.Labels, passes, item.Revision, _owner._retired, true), TileBytes);
                    }

                    (IGraphicsTexture image, int regions) = await _owner._rasterizer.RenderAsync(commands.Scene, _pixels, _pixels, format, AdmitRegionAsync, token).ConfigureAwait(false);
                    return (new TileImage(image, commands.Labels, regions, item.Revision, _owner._retired), TileBytes);
                }
                finally
                {
                    _atlasAccess.Release();
                }
            }));
        }
    }

    private sealed record Commands(DrawingScene2D Scene, int Labels);

    private sealed record TileImage(IGraphicsTexture Texture, int Labels, int Regions, long Revision, ConcurrentQueue<IGraphicsTexture> Retired, bool Composited = false) : IDisposable
    {
        private int _retired;

        internal bool IsRetired => Volatile.Read(ref _retired) != 0;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _retired, 1) == 0)
            {
                Retired.Enqueue(Texture);
            }
        }
    }
}
