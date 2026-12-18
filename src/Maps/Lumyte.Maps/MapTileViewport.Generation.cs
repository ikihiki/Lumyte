using System.Buffers;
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
    private sealed class Generation : IVirtualContentSource<MapTileId, DrawingVirtualContent2D<int>>, IDisposable
    {
        private readonly MapTileViewport _owner;
        private readonly DrawingVirtualViewport2D<MapTileId, int> _scroll;
        private readonly SemaphoreSlim _atlasAccess = new(1, 1);
        private readonly uint _pixels;
        private readonly int _columns;
        private readonly int _rows;
        private readonly View _settings;
        private readonly List<(MapTileId Id, DrawingVirtualImage2D Image)> _ready = [];
        private View _view;
        private MapTileLayout? _layout;
        private ulong? _observed;
        private DrawingVirtualFrame2D? _presentationPin;
        private Task? _stop;
        private MapTileFrame.TileStatistics? _statistics;

        internal Generation(MapTileViewport owner, View settings)
        {
            _owner = owner;
            _settings = settings;
            _pixels = checked((uint)Math.Ceiling(settings.Edge * settings.Scale));
            (_columns, _rows) = settings.RingSize(owner._ranges);
            var options = new VirtualCacheOptions
            {
                MaxCpuBytes = owner._options.MaxCommandBytes,
                MaxConcurrentBuilds = 1,
                MaxEntries = checked(_columns * _rows * 2),
            };
            var viewportOptions = new DrawingVirtualViewportOptions2D
            {
                Commands = options,
                MaxEntries = options.MaxEntries,
                ImageBudget = owner._imageBudget,
                MaxCachedImageBytes = owner._options.MaxImageBytes,
            };
            _scroll = new(this, new AtlasRasterizer(this), viewportOptions, owner.WaitForFrameAsync);
        }

        internal MapTileFrame Frame { get; private set; } = new();

        internal int ReadyCount => _ready.Count;

        private int Pending => _scroll.ActiveBuilds + (_scroll.IsRendering ? 1 : 0);

        long IVirtualContentSource<MapTileId, DrawingVirtualContent2D<int>>.EstimateCpuBytes(VirtualItem<MapTileId> item)
            => _owner._map.EstimateDrawingTileBytes(item.Key, _owner._options);

        ValueTask<VirtualContent<DrawingVirtualContent2D<int>>> IVirtualContentSource<MapTileId, DrawingVirtualContent2D<int>>.PrepareAsync(VirtualItem<MapTileId> item, VirtualBuildContext context, CancellationToken cancellationToken)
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
            if (_presentationPin is not null)
            {
                _owner._retired.Enqueue(_presentationPin);
                _presentationPin = null;
            }

            _scroll.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _atlasAccess.Dispose();
        }

        internal Task StopAsync()
        {
            if (_stop is null || _stop.IsFaulted || _stop.IsCanceled)
            {
                _stop = _scroll.StopAsync();
            }

            return _stop;
        }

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
                VirtualItemState.Ready => MapTileState.Ready,
                VirtualItemState.Failed => MapTileState.Failed,
                VirtualItemState.BudgetLimited => MapTileState.BudgetLimited,
                _ when _scroll.IsRenderingKey(id) => MapTileState.Rendering,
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
            return _stop is null && CanReuse(view) && view.Camera.Zoom == _settings.Camera.Zoom && view.Zoom == _settings.Zoom
                && view.Scale == _settings.Scale && view.Format == _settings.Format && columns <= _columns && rows <= _rows;
        }

        internal MapTileFrame Advance(View view, Generation? fallback)
        {
            if (_observed != _owner._map.DisplayRevision)
            {
                _layout = _owner._map.GetTileLayout(_owner._ranges, _layout);
                DrawingVirtualRequest2D<MapTileId>[] requests = _layout.Requests.Select(request =>
                    new DrawingVirtualRequest2D<MapTileId>(request.Item.Key, request.Item.Revision, new(0, 0, _pixels, _pixels), new(0, 0, _pixels, _pixels)) { ContentBounds = request.Item.Bounds }).ToArray();
                _scroll.Update(_layout.View, requests);
                _observed = _owner._map.DisplayRevision;
            }
            else if (_view == view && _scroll.OutstandingCount == 0 && Pending == 0)
            {
                return Frame;
            }

            _view = view;
            _scroll.Advance(_owner._options.AdvanceBudget);
            _ready.Clear();
            Exception? error = _layout!.Error;
            int labels = 0, regions = 0, limited = 0;
            IReadOnlyList<VirtualScrollItem<MapTileId>> visible = _layout.Requests.Where(request => request.Item.Bounds.Intersects(_layout.View.Visible)).OrderBy(request => request.Item.Order).ToArray();
            for (int i = 0; i < visible.Count; i++)
            {
                VirtualScrollItem<MapTileId> request = visible[i];
                if (_scroll.TryGetImage(request.Item.Key, request.Item.Revision, out DrawingVirtualImage2D? result))
                {
                    _ready.Add((request.Item.Key, result));
                    _scroll.TryGetMetadata(request.Item.Key, request.Item.Revision, out int count);
                    labels += count;
                    regions += _scroll.GetRegions(request.Item.Key, request.Item.Revision);
                }
                else
                {
                    error ??= _scroll.GetError(request.Item.Key);
                    if (_scroll.GetState(request.Item.Key) == VirtualItemState.BudgetLimited)
                    {
                        limited++;
                    }
                }
            }

            DrawingVirtualFrame2D nextPin = _scroll.AcquireFrame();
            if (_presentationPin is not null)
            {
                _owner._retired.Enqueue(_presentationPin);
            }

            _presentationPin = nextPin;
            bool complete = error is null && ReadyCount == _layout.VisibleCount;
            MapTileFrame.TileStatistics? stats = Volatile.Read(ref _statistics);
            Frame = new()
            {
                Images = Placements(view, complete ? null : fallback),
                VisibleCount = _layout.VisibleCount,
                ReadyCount = ReadyCount,
                BudgetLimitedCount = limited,
                IsComplete = complete,
                Error = error,
                Labels = labels,
                Regions = regions,
                Pending = Pending,
                CommandBuilds = _scroll.CommandBuilds,
                VisibleRenders = _scroll.VisibleRenders,
                Renders = _scroll.Renders,
                RetainedCount = _scroll.CachedCount,
                ImageBytes = _scroll.CachedImageBytes,
                CommandBytes = _scroll.CommandBytes,
                ReservedBytes = _scroll.ReservedCommandBytes,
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
            foreach ((MapTileId id, DrawingVirtualImage2D image) in _ready)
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
                    if (edge == image.Image.Width)
                    {
                        left = Math.Ceiling(left - 0.5);
                        top = Math.Ceiling(top - 0.5);
                    }

                    placements[i] = new(image.Image, new((float)left, (float)top, (float)edge, (float)edge), clip);
                }

                images.Advance(copies);
            }
        }

        private async Task<VirtualContent<DrawingVirtualContent2D<int>>> PrepareAsync(MapTileId id, ResourceLease<MapTileContent> lease, VirtualBuildContext reservation, CancellationToken token)
        {
            using (lease)
            {
                long start = Stopwatch.GetTimestamp();
                token.ThrowIfCancellationRequested();
                MapStyle style = _settings.Style.PrepareTile(lease.Value, token);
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
                        return new(new(scene, _pixels, _pixels, _settings.Format, labels), bytes, scene);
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

        private sealed class AtlasRasterizer(Generation generation) : IDrawingImageRasterizer2D
        {
            public async Task<(DrawingVirtualImage2D Image, int Regions)> RenderOwnedAsync(DrawingScene2D scene, uint width, uint height, TextureFormat format, DrawingImageReservation2D reservation, Func<CancellationToken, Task> nextFrame, CancellationToken cancellationToken = default)
            {
                using DrawingImageReservation2D owned = reservation.Move();
                await generation._atlasAccess.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    return await generation._owner._rasterizer.RenderOwnedAsync(scene, width, height, format, owned, nextFrame, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    generation._atlasAccess.Release();
                }
            }
        }
    }
}
