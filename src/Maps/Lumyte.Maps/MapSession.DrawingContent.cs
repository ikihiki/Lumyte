using System.Numerics;
using Lumyte.Execution;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;
using Lumyte.Resources;

namespace Lumyte.Maps;

/// <summary>Owns bounded CPU content builds; the UI records references without constructing tile geometry.</summary>
public sealed partial class MapSession
{
    private readonly Dictionary<DrawingKey, CachedDrawing> _drawingContents = [];
    private readonly Dictionary<DrawingKey, long> _drawingFailures = [];
    private readonly Dictionary<DrawingKey, MapLabelStyle> _requestedLabelContents = [];
    private readonly List<DrawingBuild> _drawingBuilds = [];
    private readonly DrawingContentMemoryTracker2D _drawingMemory = new();
    private long _drawingContainerBytes;
    private long _recordingPlanBytes;
    private long _drawingCpuBytes;
    private long _drawingReservedBytes;
    private ulong _drawingUse;

    /// <summary>Gets the conservative CPU charge for shared commands, geometry and recording metadata.</summary>
    public long RetainedDrawingCpuBytes => _drawingCpuBytes + (_virtualContents?.CpuBytes ?? 0);

    /// <summary>Gets the CPU reservation held by running content builds.</summary>
    public long DrawingBuildReservedBytes => _drawingReservedBytes + (_virtualContents?.ReservedBytes ?? 0);

    /// <summary>Gets the number of bounded content builds awaiting actual completion.</summary>
    public int PendingDrawingBuilds => _drawingBuilds.Count + (_virtualContents?.ActiveBuilds ?? 0);

    /// <summary>Gets the number of retained tile and text drawing definitions.</summary>
    public int ReadyDrawingContents => _drawingContents.Count + (_virtualContents?.ReadyCount ?? 0);

    /// <summary>Gets the last optional content build failure; direct recording remains available.</summary>
    public Exception? DrawingBuildError { get; private set; }

    private static bool DrawingPass(MapStyleLayer paint, out PassKey key)
    {
        if (paint.Label is null && paint.PointRadius is null && paint.Dash is null && paint.Paint.Root is SolidPaintNode2D solid)
        {
            key = new(paint.SourceLayer, solid.Color, paint.Stroke, paint.Rule);
            return true;
        }

        key = default;
        return false;
    }

    private bool TryRecordDrawingContent(DrawingCanvas2D canvas, MapStyleLayer paint, Entry entry, Placement placement, int copy, double cameraX, double cameraY)
    {
        if (paint.Rule is { } rule && (Camera.Zoom < rule.MinZoom || Camera.Zoom >= rule.MaxZoom))
        {
            return true;
        }

        if (!DrawingPass(paint, out PassKey pass))
        {
            return false;
        }

        var key = new DrawingKey(entry.Lease!.Value, pass, 0, default);
        if (!TryGetDrawing(key, out CachedDrawing? cached))
        {
            if (!_options.DeferUnpreparedTileDrawing)
            {
                return false;
            }

            Entry? ancestor = null;
            MapTileId id = entry.Id;
            for (int depth = 0; depth < _options.MaxFallbackDepth && id.Zoom > 0; depth++)
            {
                id = new(id.Zoom - 1, id.X / 2, id.Y / 2);
                ancestor = _entries.FirstOrDefault(candidate => candidate.Id == id && !candidate.Retiring && candidate.Lease is not null);
                if (ancestor?.Lease is not null && TryGetDrawing(new(ancestor.Lease.Value, pass, 0, default), out cached))
                {
                    entry = ancestor;
                    break;
                }
            }

            if (cached is null)
            {
                if (UsesVirtualContent)
                {
                    if (_virtualContents?.GetState(key) != Lumyte.Virtualization.VirtualItemState.Pending)
                    {
                        return false;
                    }

                    canvas.DeferPreparationGroup();
                    return true;
                }

                // A marker must have a producer. Failed or unadmitted optional caching
                // cannot leave visible geometry permanently missing.
                bool building = _drawingBuilds.Any(build => build.Key == key);
                long available = LegacyDrawingLimit - _drawingCpuBytes - _drawingReservedBytes;
                if (!building && (available < 4096 || !CanBuildDrawing(key) || entry.Retiring || ((_spatial || _options.SelectVisibleTiles) && !IsVisible(entry.Id))))
                {
                    return false;
                }

                canvas.DeferPreparationGroup();
                return true;
            }
        }

        cached.LastUse = _drawingUse;
        double count = 1 << entry.Id.Zoom;
        double x = entry.Id.X + ((placement.First + copy) * count);
        double left = (((x / count) - cameraX) * placement.World) + (_viewport.X / 2.0);
        double top = (((entry.Id.Y / count) - cameraY) * placement.World) + (_viewport.Y / 2.0);
        float scale = (float)(placement.World / count / 512);
        canvas.DrawContent(cached.Content, Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation((float)left, (float)top));
        return true;
    }

    private bool TryRecordLabelContent(DrawingCanvas2D canvas, TextLayout2D layout, MapLabelStyle style, Vector2 origin, GlyphPlacement[]? curved)
    {
        if (_options.MaxRetainedDrawingCpuBytes == 0)
        {
            return false;
        }

        var key = new DrawingKey(layout, default, style.HaloWidth, style.HaloColor);
        if (!TryGetDrawing(key, out CachedDrawing? cached))
        {
            if (_requestedLabelContents.Count < _options.MaxLabels)
            {
                _requestedLabelContents.TryAdd(key, style);
            }

            return false;
        }

        cached.LastUse = _drawingUse;
        if (curved is null)
        {
            canvas.DrawContent(cached.Content, Matrix3x2.CreateTranslation(origin));
            return true;
        }

        // Preserve the existing per-label halo-then-fill order, not a global halo pass.
        for (int pass = style.HaloWidth > 0 ? 0 : 1; pass < 2; pass++)
        {
            var instances = new PrecomputedDrawingContentInstance2D[curved.Length];
            for (int index = 0; index < curved.Length; index++)
            {
                GlyphPlacement glyph = curved[index];
                int glyphIndex = cached.GlyphIndices![glyph.Geometry];
                instances[index] = new(pass == 0 ? cached.Halos![glyphIndex] : cached.Fills![glyphIndex], glyph.Transform * Matrix3x2.CreateTranslation(origin));
            }

            canvas.DrawContentInstances(instances);
        }

        return true;
    }

    private void AdvanceDrawingContents()
    {
        AdvanceVirtualContent();
        int publications = 0;
        for (int index = _drawingBuilds.Count - 1; index >= 0 && publications < _options.MaxPublicationsPerAdvance; index--)
        {
            DrawingBuild build = _drawingBuilds[index];
            if (build.Operation is not { IsCompleted: true } operation)
            {
                continue;
            }

            publications++;
            _drawingBuilds.RemoveAt(index);
            _drawingReservedBytes -= build.Reservation;
            try
            {
                operation.GetAwaiter().GetResult();
                bool current = build.Entry is null
                    ? IsCurrentLabelKey(build.Key)
                    : !build.Entry.Retiring && ReferenceEquals(build.Entry.Lease?.Value, build.Key.Source)
                        && _style.Layers.Any(paint => DrawingPass(paint, out PassKey pass) && pass == build.Key.Pass);
                if (!_stopping && current && build.Result is { } result)
                {
                    // Give a newly published definition one recording opportunity before eviction.
                    result.LastUse = _drawingUse;
                    RemoveDrawingContent(build.Key);
                    _drawingContents[build.Key] = result;
                    foreach (PrecomputedDrawingContent2D definition in result.Definitions())
                    {
                        _drawingMemory.Add(definition);
                    }

                    _drawingContainerBytes += result.ContainerBytes;
                    _drawingCpuBytes = _drawingMemory.EstimatedCpuBytes + _drawingContainerBytes + _recordingPlanBytes;
                    Notify();
                }
            }
            catch (ExecutionQueueFullException)
            {
                // Admission failure is retryable; no partial result was published.
            }
            catch (OperationCanceledException) when (build.Cancellation.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                DrawingBuildError = error;
                if (_drawingFailures.Count >= 4096)
                {
                    _drawingFailures.Remove(_drawingFailures.Keys.First());
                }

                _drawingFailures[build.Key] = build.Entered ? build.Reservation : long.MaxValue;

                // The last recording may contain a pending marker for this build.
                // Publish failure too so the UI records the ordinary fallback.
                Notify();
            }
            finally
            {
                build.Dispose();
            }
        }

        if (_stopping || _options.MaxRetainedDrawingCpuBytes == 0 || _viewport.X <= 0 || _viewport.Y <= 0)
        {
            return;
        }

        foreach (Entry entry in _entries)
        {
            if (UsesVirtualContent || entry.Lease is null || entry.Retiring || ((_spatial || _options.SelectVisibleTiles) && !IsVisible(entry.Id)))
            {
                continue;
            }

            foreach (MapStyleLayer paint in _style.Layers)
            {
                if (!DrawingPass(paint, out PassKey pass) || !TryPlacement(new(entry, entry.Id), paint, out _, out _)
                    || (paint.Rule is { } rule && (Camera.Zoom < rule.MinZoom || Camera.Zoom >= rule.MaxZoom)))
                {
                    continue;
                }

                var key = new DrawingKey(entry.Lease.Value, pass, 0, default);
                if (!CanBuildDrawing(key) || _drawingBuilds.Any(build => ReferenceEquals(build.Entry, entry)))
                {
                    continue;
                }

                long reservation = DrawingReservation();
                if (reservation < 4096 || _drawingBuilds.Count >= Math.Min(2, _options.MaxInFlightTiles))
                {
                    return;
                }

                var paths = new Dictionary<MapTileFeature, Path2D>(ReferenceEqualityComparer.Instance);
                foreach (CachedDrawing cached in _drawingContents.Where(pair => ReferenceEquals(pair.Key.Source, entry.Lease.Value)).Select(pair => pair.Value))
                {
                    if (cached.Paths is not null)
                    {
                        foreach ((MapTileFeature feature, Path2D path) in cached.Paths)
                        {
                            paths.TryAdd(feature, path);
                        }
                    }
                }

                PrecomputedDrawingContent2D? reusable = _drawingContents.FirstOrDefault(pair => ReferenceEquals(pair.Key.Source, entry.Lease.Value) && pair.Key.Pass.Layer == pass.Layer).Value?.Content;
                var build = new DrawingBuild(key, reservation, entry, entry.Reference!.Pin(), paint, null, null, paths, reusable, Camera.Zoom);
                StartDrawingBuild(build);
                break;
            }
        }

        foreach ((DrawingKey key, MapLabelStyle style) in _requestedLabelContents)
        {
            if (_drawingBuilds.Count >= Math.Min(2, _options.MaxInFlightTiles))
            {
                break;
            }

            long reservation = DrawingReservation();
            if (CanBuildDrawing(key) && reservation >= 4096)
            {
                StartDrawingBuild(new(key, reservation, null, null, null, (TextLayout2D)key.Source, style, null, null, Camera.Zoom));
            }
        }
    }

    private bool IsCurrentLabelKey(DrawingKey key)
        => key.Source is TextLayout2D layout && _style.Layers.Any(paint => paint.Label is { } label && label.HaloWidth == key.HaloWidth && label.HaloColor == key.HaloColor && label.ContainsLayout(layout));

    private void InvalidateDrawingStyles()
    {
        foreach (Entry entry in _entries)
        {
            ClearRecordingCosts(entry);
        }

        foreach (DrawingKey key in _drawingContents.Keys.Concat(_drawingFailures.Keys).Distinct().ToArray())
        {
            bool current = key.Source is TextLayout2D ? IsCurrentLabelKey(key)
                : _style.Layers.Any(paint => DrawingPass(paint, out PassKey pass) && pass == key.Pass);
            if (!current)
            {
                if (_drawingContents.TryGetValue(key, out CachedDrawing? obsolete))
                {
                    obsolete.LastUse = 0;
                }

                _drawingFailures.Remove(key);
            }
        }

        _requestedLabelContents.Clear();
        foreach (DrawingBuild build in _drawingBuilds)
        {
            bool current = build.Entry is null ? IsCurrentLabelKey(build.Key)
                : _style.Layers.Any(paint => DrawingPass(paint, out PassKey pass) && pass == build.Key.Pass);
            if (!current)
            {
                build.Cancellation.Cancel();
            }
        }
    }

    private bool CanBuildDrawing(DrawingKey key)
    {
        long available = Math.Min(16 * 1024 * 1024, LegacyDrawingLimit - _drawingCpuBytes - _drawingReservedBytes);
        return !_drawingContents.ContainsKey(key) && !_drawingBuilds.Any(build => build.Key == key)
            && (!_drawingFailures.TryGetValue(key, out long failed) || failed < available);
    }

    private long DrawingReservation()
    {
        long available = LegacyDrawingLimit - _drawingCpuBytes - _drawingReservedBytes;
        while (available < 4096)
        {
            DrawingKey? oldest = null;
            ulong lastUse = ulong.MaxValue;
            foreach ((DrawingKey key, CachedDrawing cached) in _drawingContents)
            {
                if (cached.LastUse < _drawingUse && cached.LastUse < lastUse)
                {
                    oldest = key;
                    lastUse = cached.LastUse;
                }
            }

            if (oldest is null)
            {
                break;
            }

            RemoveDrawingContent(oldest.Value);
            available = LegacyDrawingLimit - _drawingCpuBytes - _drawingReservedBytes;
        }

        return Math.Min(16 * 1024 * 1024, Math.Max(0, available));
    }

    private void StartDrawingBuild(DrawingBuild build)
    {
        _drawingReservedBytes += build.Reservation;
        _drawingBuilds.Add(build);
        build.Operation = _resources.ExecuteCpuWorkAsync<MapTileContent>(build, build.Cancellation.Token).AsTask();
    }

    private void RemoveDrawingContent(DrawingKey key)
    {
        if (!_drawingContents.Remove(key, out CachedDrawing? cached))
        {
            return;
        }

        foreach (PrecomputedDrawingContent2D definition in cached.Definitions())
        {
            _drawingMemory.Remove(definition);
        }

        _drawingContainerBytes -= cached.ContainerBytes;
        _drawingCpuBytes = _drawingMemory.EstimatedCpuBytes + _drawingContainerBytes + _recordingPlanBytes;
    }

    private void ClearDrawingContents(Entry entry)
    {
        ClearVirtualContent(entry);
        if (entry.Lease is not null)
        {
            foreach (DrawingKey key in _drawingContents.Keys.Where(key => ReferenceEquals(key.Source, entry.Lease.Value)).ToArray())
            {
                RemoveDrawingContent(key);
            }

            foreach (DrawingKey key in _drawingFailures.Keys.Where(key => ReferenceEquals(key.Source, entry.Lease.Value)).ToArray())
            {
                _drawingFailures.Remove(key);
            }
        }

        foreach (DrawingBuild build in _drawingBuilds.Where(build => ReferenceEquals(build.Entry, entry)))
        {
            build.Cancellation.Cancel();
        }
    }

    private async Task DisposeDrawingContentsAsync()
    {
        if (_virtualContents is not null)
        {
            await _virtualContents.DisposeAsync().ConfigureAwait(false);
            _virtualLayout!.Set([], []);
            _virtualPrefetch.Clear();
        }

        foreach (DrawingBuild build in _drawingBuilds)
        {
            build.Cancellation.Cancel();
        }

        foreach (DrawingBuild build in _drawingBuilds)
        {
            try
            {
                if (build.Operation is not null)
                {
                    await build.Operation.ConfigureAwait(false);
                }
            }
            catch (Exception error)
            {
                DrawingBuildError = error;
            }
            finally
            {
                build.Dispose();
            }
        }

        _drawingBuilds.Clear();
        _drawingContents.Clear();
        _drawingMemory.Clear();
        _drawingFailures.Clear();
        _requestedLabelContents.Clear();
        _drawingContainerBytes = _drawingReservedBytes = 0;
        _drawingCpuBytes = _recordingPlanBytes;
    }

    private readonly record struct PassKey(string? Layer, SRgba<float> Color, StrokeStyle2D? Stroke, MapStyleRule? Rule);

    private readonly record struct DrawingKey(object Source, PassKey Pass, float HaloWidth, SRgba<float> HaloColor)
    {
        public bool Equals(DrawingKey other)
            => ReferenceEquals(Source, other.Source) && Pass == other.Pass && HaloWidth == other.HaloWidth && HaloColor == other.HaloColor;

        public override int GetHashCode()
            => HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Source), Pass, HaloWidth, HaloColor);
    }

    private readonly record struct DrawingPreparationKey(MapTileId Owner, double WorldCopy, PassKey Pass);

    private sealed class CachedDrawing(PrecomputedDrawingContent2D content)
    {
        internal PrecomputedDrawingContent2D Content { get; } = content;

        internal Dictionary<MapTileFeature, Path2D>? Paths { get; init; }

        internal Dictionary<TextGeometry2D, int>? GlyphIndices { get; init; }

        internal PrecomputedDrawingContent2D[]? Fills { get; init; }

        internal PrecomputedDrawingContent2D[]? Halos { get; init; }

        internal ulong LastUse { get; set; }

        internal long ContainerBytes => 256L + ((Paths?.Count ?? 0) * 64L) + ((GlyphIndices?.Count ?? 0) * 96L);

        internal IEnumerable<PrecomputedDrawingContent2D> Definitions()
        {
            yield return Content;
            foreach (PrecomputedDrawingContent2D fill in Fills ?? [])
            {
                yield return fill;
            }

            foreach (PrecomputedDrawingContent2D halo in Halos ?? [])
            {
                yield return halo;
            }
        }
    }

    private sealed class DrawingBuild(DrawingKey key, long reservation, Entry? entry, ResourceLease<MapTileContent>? lease, MapStyleLayer? paint, TextLayout2D? layout, MapLabelStyle? labelStyle, Dictionary<MapTileFeature, Path2D>? sharedPaths, PrecomputedDrawingContent2D? reusable, double zoom) : IResourceStreamWork, IDisposable
    {
        internal DrawingKey Key { get; } = key;

        internal long Reservation { get; } = reservation;

        internal Entry? Entry { get; } = entry;

        internal MapLabelStyle? LabelStyle { get; } = labelStyle;

        internal CancellationTokenSource Cancellation { get; } = new();

        internal Task? Operation { get; set; }

        internal CachedDrawing? Result { get; private set; }

        internal bool Entered { get; private set; }

        public void Dispose()
        {
            lease?.Dispose();
            Cancellation.Dispose();
        }

        public ValueTask ExecuteAsync(CancellationToken cancellationToken)
        {
            Entered = true;
            var options = new DrawingContentPrecomputationOptions2D { ExpectedMaximumPhysicalScale = 4, MaxCpuBytes = Math.Max(1, Reservation / 2), AllowDeferredGeometry = true };
            Result = layout is null ? BuildTile(options, cancellationToken) : BuildLabel(options, cancellationToken);
            long bytes = DrawingContentCompiler2D.EstimateRetainedCpuBytes(Result.Definitions().ToArray()) + Result.ContainerBytes;
            if (bytes > Reservation)
            {
                Result = null;
                throw new NotSupportedException("The tile drawing result exceeds its reserved CPU budget.");
            }

            return ValueTask.CompletedTask;
        }

        private CachedDrawing BuildTile(DrawingContentPrecomputationOptions2D options, CancellationToken cancellationToken)
        {
            var canvas = new Canvas2D();
            var paths = new Dictionary<MapTileFeature, Path2D>(ReferenceEqualityComparer.Instance);
            long inputBytes = 256;
            canvas.Begin();
            foreach (MapTileLayer layer in lease!.Value.Layers)
            {
                if (layer.Name != paint!.SourceLayer)
                {
                    continue;
                }

                foreach (MapTileFeature feature in layer.Features)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if ((paint.Rule is not null && !paint.Rule.Matches(feature, zoom))
                        || (paint.Stroke is null ? feature.GeometryType != MapGeometryType.Polygon
                            : feature.GeometryType != MapGeometryType.LineString && !(feature.GeometryType == MapGeometryType.Polygon && paint.Rule?.GeometryType == MapGeometryType.Polygon)))
                    {
                        continue;
                    }

                    long charge = 512L + (feature.Paths.Sum(path => (long)path.Points.Length + 1) * 64);
                    if (charge > (Reservation / 2) - inputBytes)
                    {
                        throw new NotSupportedException("Tile command construction exceeds its CPU Reservation.");
                    }

                    inputBytes += charge;
                    if (sharedPaths is null || !sharedPaths.TryGetValue(feature, out Path2D? path))
                    {
                        var builder = new PathBuilder2D();
                        foreach (MapTilePath contour in feature.Paths)
                        {
                            for (int index = 0; index < contour.Points.Length; index++)
                            {
                                MapPoint point = contour.Points[index];
                                var position = new Vector2((float)(point.X * 512.0 / layer.Extent), (float)(point.Y * 512.0 / layer.Extent));
                                if (index == 0)
                                {
                                    builder.MoveTo(position);
                                }
                                else
                                {
                                    builder.LineTo(position);
                                }
                            }

                            if (feature.GeometryType == MapGeometryType.Polygon)
                            {
                                builder.Close();
                            }
                        }

                        path = builder.Build(PathOptimizationHints2D.ReuseGeometry | PathOptimizationHints2D.PreferLowPreparationCost);
                    }

                    paths[feature] = path;
                    if (paint.Stroke is { } stroke)
                    {
                        canvas.StrokePath(path, paint.Paint, stroke with { MetricSpace = StrokeMetricSpace2D.ContentParent });
                    }
                    else
                    {
                        canvas.FillPath(path, paint.Paint);
                    }
                }
            }

            DrawList2D drawing = canvas.End();
            PrecomputedDrawingContent2D prepared = reusable is null ? DrawingContentCompiler2D.Precompute(drawing, options, cancellationToken) : DrawingContentCompiler2D.Precompute(drawing, options, reusable, cancellationToken);
            return new(prepared) { Paths = paths };
        }

        private CachedDrawing BuildLabel(DrawingContentPrecomputationOptions2D options, CancellationToken cancellationToken)
        {
            long inputBytes = 256;
            foreach (TextGeometry2D glyph in layout!.Geometry)
            {
                cancellationToken.ThrowIfCancellationRequested();
                inputBytes += 1024L + (glyph.Path.Segments.Count * 64L);
                if (inputBytes > Reservation / 2)
                {
                    throw new NotSupportedException("Text command construction exceeds its CPU reservation.");
                }
            }

            var canvas = new Canvas2D();
            canvas.Begin();
            for (int pass = LabelStyle!.HaloWidth > 0 ? 0 : 1; pass < 2; pass++)
            {
                foreach (TextGeometry2D glyph in layout!.Geometry)
                {
                    AddGlyph(canvas, glyph, pass == 0);
                }
            }

            PrecomputedDrawingContent2D whole = DrawingContentCompiler2D.Precompute(canvas.End(), options, cancellationToken);
            var fills = new PrecomputedDrawingContent2D[layout!.Geometry.Count];
            PrecomputedDrawingContent2D[] halos = LabelStyle.HaloWidth > 0 ? new PrecomputedDrawingContent2D[fills.Length] : [];
            var indices = new Dictionary<TextGeometry2D, int>(ReferenceEqualityComparer.Instance);
            for (int index = 0; index < fills.Length; index++)
            {
                TextGeometry2D glyph = layout.Geometry[index];
                indices.TryAdd(glyph, index);
                canvas.Begin();
                AddGlyph(canvas, glyph, false);
                fills[index] = DrawingContentCompiler2D.Precompute(canvas.End(), options, whole, cancellationToken);
                if (halos.Length != 0)
                {
                    canvas.Begin();
                    AddGlyph(canvas, glyph, true);
                    halos[index] = DrawingContentCompiler2D.Precompute(canvas.End(), options, whole, cancellationToken);
                }
            }

            return new(whole) { Fills = fills, Halos = halos, GlyphIndices = indices };
        }

        private void AddGlyph(DrawingCanvas2D canvas, TextGeometry2D glyph, bool halo)
        {
            if (halo)
            {
                canvas.StrokePath(glyph.Path, LabelStyle!.HaloColor, new() { Width = LabelStyle.HaloWidth, Join = LineJoin2D.Round });
            }
            else
            {
                canvas.FillPath(glyph.Path, glyph.Paint);
            }
        }
    }
}
