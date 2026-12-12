using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Records immutable adopted map data through the borrowed host canvas.</summary>
public sealed partial class MapSession
{
    private readonly object _labelPreparationIdentity = new();
    private (double X, double Y, double World)? _labelPreparationOrigin;
    private long _drawingPathBytes;

    private double LabelVisibilityMargin => _style.Layers.Count == 0 ? 0 : _style.Layers.Max(paint => ActiveLabelMargin(paint));

    /// <summary>Records background and globally ordered style passes; no loading or publication occurs.</summary>
    /// <param name="canvas">Already begun canvas. Its transform and clip are restored even on failure.</param>
    public void Record(DrawingCanvas2D canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        Enter(false);
        try
        {
            if (_viewport.X <= 0 || _viewport.Y <= 0)
            {
                LastRecordedLabels = 0;
                return;
            }

            _drawingUse++;
            _requestedLabelContents.Clear();
            List<DrawItem> items = GetDrawItems();
            ValidateRecordingBudget(items);
            LabelCollisionIndex labelBoxes = _labelCollisions;
            labelBoxes.Clear();
            canvas.Save();
            try
            {
                canvas.ClipRect(new(0, 0, _viewport.X, _viewport.Y));
                canvas.FillRect(new(0, 0, _viewport.X, _viewport.Y), _style.Background);
                foreach (MapStyleLayer paint in _style.Layers)
                {
                    if (paint.Label is not null)
                    {
                        (double cameraX, double cameraY) = Camera.Project();
                        double world = 512 * Math.Pow(2, Camera.Zoom);
                        _labelPreparationOrigin ??= (cameraX, cameraY, world);
                        (double originX, double originY, double originWorld) = _labelPreparationOrigin.Value;
                        Matrix3x2 labelView = Matrix3x2.CreateScale((float)(world / originWorld)) * Matrix3x2.CreateTranslation((float)(((originX - cameraX) * world) + (_viewport.X / 2)), (float)(((originY - cameraY) * world) + (_viewport.Y / 2)));
                        canvas.SetPreparationGroup(new LabelPreparationLayerKey(_labelPreparationIdentity, _style), labelView);
                    }
                    else
                    {
                        canvas.SetPreparationGroup(null);
                    }

                    foreach (DrawItem item in items)
                    {
                        Entry entry = item.Entry;
                        if (!TryPlacement(item, paint, out Placement placement, out int copies))
                        {
                            continue;
                        }

                        for (int copy = 0; copy < copies; copy++)
                        {
                            (double cameraX, double cameraY) = Camera.Project();
                            double count = 1 << item.Owner.Zoom;
                            double tileX = item.Owner.X + ((placement.First + copy) * count);
                            double left = (((tileX / count) - cameraX) * placement.World) + (_viewport.X / 2.0);
                            double right = ((((tileX + 1) / count) - cameraX) * placement.World) + (_viewport.X / 2.0);
                            double bottom = ((((item.Owner.Y + 1) / count) - cameraY) * placement.World) + (_viewport.Y / 2.0);
                            if (paint.Label is not null)
                            {
                                RecordLabels(canvas, paint, item, placement, copy, cameraX, cameraY, labelBoxes);
                                continue;
                            }

                            canvas.Save();
                            try
                            {
                                if (DrawingPass(paint, out PassKey preparationPass))
                                {
                                    canvas.SetPreparationGroup(new DrawingPreparationKey(item.Owner, placement.First + copy, preparationPass), Matrix3x2.CreateScale((float)((right - left) / 512)) * Matrix3x2.CreateTranslation((float)left, (float)placement.Top));
                                }

                                canvas.ClipOwnershipRect(new Vector2((float)left, (float)placement.Top), new Vector2((float)right, (float)bottom));
                                if (TryRecordDrawingContent(canvas, paint, entry, placement, copy, cameraX, cameraY))
                                {
                                    continue;
                                }

                                foreach (MapTileLayer layer in entry.Lease!.Value.Layers)
                                {
                                    if (layer.Name != paint.SourceLayer)
                                    {
                                        continue;
                                    }

                                    foreach (MapTileFeature feature in layer.Features)
                                    {
                                        if (!Eligible(feature, paint))
                                        {
                                            continue;
                                        }

                                        double sourceCount = 1 << entry.Id.Zoom;
                                        double sourceX = entry.Id.X + ((placement.First + copy) * sourceCount);
                                        double sourceLeft = (((sourceX / sourceCount) - cameraX) * placement.World) + (_viewport.X / 2.0);
                                        double sourceTop = (((entry.Id.Y / sourceCount) - cameraY) * placement.World) + (_viewport.Y / 2.0);
                                        Placement sourcePlacement = new(sourceLeft, sourceTop, placement.World / sourceCount, placement.World, 0);
                                        if (paint.PointRadius is { } radius)
                                        {
                                            foreach (MapTilePath path in feature.Paths)
                                            {
                                                foreach (MapPoint point in path.Points)
                                                {
                                                    var center = new Vector2((float)(sourceLeft + (point.X * sourcePlacement.Size / layer.Extent)), (float)(sourceTop + (point.Y * sourcePlacement.Size / layer.Extent)));
                                                    canvas.FillCircle(center, radius, paint.Paint);
                                                }
                                            }

                                            continue;
                                        }

                                        if (paint.Dash is not null)
                                        {
                                            RecordDashed(canvas, feature, layer.Extent, sourcePlacement, paint);
                                            continue;
                                        }

                                        bool local = paint.Paint.Root is SolidPaintNode2D;
                                        Path2D geometry = local ? BuildPath(entry, feature, layer.Extent, sourcePlacement.Size)
                                            : BuildViewportPath(feature, layer.Extent, sourceLeft, sourceTop, sourcePlacement.Size);
                                        canvas.Save();
                                        try
                                        {
                                            if (local)
                                            {
                                                canvas.Translate(new((float)sourceLeft, (float)sourceTop));
                                            }

                                            if (paint.Stroke is { } stroke)
                                            {
                                                canvas.StrokePath(geometry, paint.Paint, stroke);
                                            }
                                            else
                                            {
                                                canvas.FillPath(geometry, paint.Paint, FillRule2D.NonZero);
                                            }
                                        }
                                        finally
                                        {
                                            canvas.Restore();
                                        }
                                    }
                                }
                            }
                            finally
                            {
                                canvas.Restore();
                            }
                        }
                    }
                }
            }
            finally
            {
                canvas.Restore();
            }

            LastRecordedLabels = labelBoxes.Count;
        }
        finally
        {
            _entered = false;
        }
    }

    private static Path2D BuildViewportPath(MapTileFeature feature, uint extent, double left, double top, double size)
    {
        // Nonconstant paints retain their existing viewport coordinate system.
        var builder = new PathBuilder2D();
        foreach (MapTilePath path in feature.Paths)
        {
            for (int index = 0; index < path.Points.Length; index++)
            {
                MapPoint point = path.Points[index];
                var position = new Vector2((float)(left + (point.X * size / extent)), (float)(top + (point.Y * size / extent)));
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

        return builder.Build(PathOptimizationHints2D.PreferLowPreparationCost);
    }

    private static bool Eligible(MapTileFeature feature, MapStyleLayer paint, double zoom, bool checkLayout = true)
        => (paint.Rule is null || paint.Rule.Matches(feature, zoom)) && (paint.Label is not null
            ? (paint.Label.Placement == MapLabelPlacement.Point ? feature.GeometryType == MapGeometryType.Point
                : paint.Label.Placement == MapLabelPlacement.PolygonInterior ? feature.GeometryType == MapGeometryType.Polygon
                : feature.GeometryType == MapGeometryType.LineString) && (!checkLayout || paint.Label.TryGet(feature, out _, out _))
            : paint.PointRadius is not null
            ? feature.GeometryType == MapGeometryType.Point
            : paint.Stroke is null ? feature.GeometryType == MapGeometryType.Polygon
            : feature.GeometryType == MapGeometryType.LineString || (feature.GeometryType == MapGeometryType.Polygon && paint.Rule?.GeometryType == MapGeometryType.Polygon));

    private static RecordingCost ComputeRecordingCost(MapTileContent source, MapTileId sourceId, MapStyleLayer paint, double zoom, long remaining, long metadataBudget, int maxLabelCandidates, CancellationToken cancellationToken)
    {
        long metadataBytes = 128;
        List<LabelFeatureCandidate>? features = paint.Label is not null && metadataBudget >= 128 ? [] : null;
        double sourceSize = (512 * Math.Pow(2, zoom)) / (1 << sourceId.Zoom);
        long labelCandidates = 0;
        long perCopy = 256;
        foreach (MapTileLayer layer in source.Layers)
        {
            if (layer.Name != paint.SourceLayer)
            {
                continue;
            }

            foreach (MapTileFeature feature in layer.Features)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Eligible(feature, paint, zoom, false))
                {
                    continue;
                }

                if (paint.Label is { } labels)
                {
                    if (!labels.TryGet(feature, out TextLayout2D? layout, out long labelCharge))
                    {
                        continue;
                    }

                    long vertices = 0;
                    foreach (MapTilePath path in feature.Paths)
                    {
                        vertices += path.Points.Length;
                    }

                    long candidates = labels.Placement == MapLabelPlacement.Point ? vertices
                        : labels.Placement == MapLabelPlacement.PolygonInterior ? 1 : feature.Paths.Length;
                    if (labels.RepeatDistance > 0)
                    {
                        double repeats = 0;
                        foreach (MapTilePath path in feature.Paths)
                        {
                            repeats += 1 + Math.Ceiling(SourceLineLength(path, sourceSize, layer.Extent) / labels.RepeatDistance);
                        }

                        if (!double.IsFinite(repeats) || repeats > maxLabelCandidates)
                        {
                            throw new InvalidOperationException("Map repeated-label candidate reservation exceeded before recording.");
                        }

                        candidates = (long)repeats;
                    }

                    labelCandidates = checked(labelCandidates + candidates);
                    if (labelCandidates > maxLabelCandidates)
                    {
                        throw new InvalidOperationException("Map label candidate reservation exceeded before recording.");
                    }

                    perCopy = checked(perCopy + (labelCharge * candidates) + (vertices * 128));
                    if (perCopy > remaining)
                    {
                        throw new InvalidOperationException("Map recording CPU reservation exceeded before allocating label plans.");
                    }

                    AddLabelCandidate(ref features, ref metadataBytes, metadataBudget, feature, layer.Extent, layout!, labels, sourceSize);
                    continue;
                }

                long charge = 1024;
                if (paint.Dash is { } dash)
                {
                    double size = (512 * Math.Pow(2, zoom)) / (1 << sourceId.Zoom);
                    double fragments = 0;
                    foreach (MapTilePath path in feature.Paths)
                    {
                        int segments = feature.GeometryType == MapGeometryType.Polygon ? path.Points.Length : path.Points.Length - 1;
                        for (int i = 0; i < segments; i++)
                        {
                            MapPoint a = path.Points[i];
                            MapPoint b = path.Points[(i + 1) % path.Points.Length];
                            double dx = (double)b.X - a.X;
                            double dy = (double)b.Y - a.Y;
                            fragments += 2 + (Math.Sqrt((dx * dx) + (dy * dy)) * size / layer.Extent / dash.Minimum);
                        }
                    }

                    if (!double.IsFinite(fragments) || fragments > remaining / 1024)
                    {
                        throw new InvalidOperationException("Map dash conversion exceeds its CPU recording reservation.");
                    }

                    charge = checked(charge + ((long)Math.Ceiling(fragments) * 1024));
                }

                foreach (MapTilePath path in feature.Paths)
                {
                    charge = checked(charge + 256 + ((paint.PointRadius is null ? 192L : 2048L) * (path.Points.Length + 1)));
                }

                perCopy = checked(perCopy + charge);
            }
        }

        if (perCopy > remaining)
        {
            throw new InvalidOperationException("Map recording CPU reservation exceeded before allocating paths.");
        }

        return new(zoom, perCopy, labelCandidates, features?.ToArray(), metadataBytes);
    }

    private Path2D BuildPath(Entry entry, MapTileFeature feature, uint extent, double size)
    {
        if (entry.DrawingPathSize != size)
        {
            ClearDrawingPaths(entry);
            entry.DrawingPathSize = size;
        }

        if (entry.DrawingPaths.TryGetValue(feature, out (uint Extent, Path2D Path) cached) && cached.Extent == extent)
        {
            return cached.Path;
        }

        var builder = new PathBuilder2D();
        foreach (MapTilePath path in feature.Paths)
        {
            for (int index = 0; index < path.Points.Length; index++)
            {
                MapPoint point = path.Points[index];
                var position = new Vector2((float)(point.X * size / extent), (float)(point.Y * size / extent));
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

        Path2D result = builder.Build(PathOptimizationHints2D.ReuseGeometry | PathOptimizationHints2D.PreferLowPreparationCost);
        long bytes = checked(256L + ((long)result.Segments.Count * 32));
        long budget = Math.Min(16 * 1024 * 1024, _options.MaxRecordingCpuBytes / 4);
        if (!entry.DrawingPaths.ContainsKey(feature) && bytes <= budget - _drawingPathBytes)
        {
            entry.DrawingPaths.Add(feature, (extent, result));
            entry.DrawingPathBytes += bytes;
            _drawingPathBytes += bytes;
        }

        return result;
    }

    private void ClearDrawingPaths(Entry entry)
    {
        _drawingPathBytes -= entry.DrawingPathBytes;
        entry.DrawingPathBytes = 0;
        entry.DrawingPaths.Clear();
    }

    private double ActiveLabelMargin(MapStyleLayer paint)
        => paint.Label is not null && (paint.Rule is null || (Camera.Zoom >= paint.Rule.MinZoom && Camera.Zoom < paint.Rule.MaxZoom)) ? paint.Label.VisibilityMargin : 0;

    private bool Eligible(MapTileFeature feature, MapStyleLayer paint, bool checkLayout = true)
        => Eligible(feature, paint, Camera.Zoom, checkLayout);

    private bool TryLabelAnchor(MapPoint point, uint extent, DrawItem item, Placement placement, int copy, double cameraX, double cameraY, out Vector2 anchor)
    {
        anchor = default;
        long factor = 1L << (item.Owner.Zoom - item.Entry.Id.Zoom);
        Int128 left = (Int128)(item.Owner.X - (item.Entry.Id.X * factor)) * extent;
        Int128 top = (Int128)(item.Owner.Y - (item.Entry.Id.Y * factor)) * extent;
        Int128 x = (Int128)point.X * factor;
        Int128 y = (Int128)point.Y * factor;
        if (x < left || x >= left + extent || y < top || y >= top + extent)
        {
            return false;
        }

        anchor = ProjectSourceAnchor(point.X, point.Y, extent, item, placement, copy, cameraX, cameraY);
        return true;
    }

    private List<DrawItem> GetDrawItems()
    {
        if (!_spatial)
        {
            return _entries.Select(entry => new DrawItem(entry, entry.Id)).ToList();
        }

        var result = new List<DrawItem>();
        foreach (MapTileId owner in SelectVisible(out _))
        {
            MapTileId source = owner;
            for (int level = 0; level <= _options.MaxFallbackDepth && source.Zoom >= _tiles.MinZoom; level++)
            {
                Entry? entry = _entries.FirstOrDefault(entry => entry.Id == source && !entry.Retiring
                    && entry.Lease is not null && IsCurrent(entry));
                if (entry is not null)
                {
                    result.Add(new(entry, owner));
                    break;
                }

                source = new(source.Zoom - 1, source.X / 2, source.Y / 2);
            }
        }

        return result;
    }

    private bool TryPlacement(DrawItem item, MapStyleLayer paint, out Placement placement, out int copies)
    {
        placement = default;
        copies = 0;
        Entry entry = item.Entry;
        if (entry.Lease is null || (_spatial ? !IsCurrent(entry) : _options.SelectVisibleTiles && entry.Id.Zoom != SourceZoom))
        {
            return false;
        }

        (double cameraX, double cameraY) = Camera.Project();
        double world = 512 * Math.Pow(2, Camera.Zoom);
        double count = 1 << item.Owner.Zoom;
        double size = world / count;
        double margin = ActiveLabelMargin(paint);
        double top = (((item.Owner.Y / count) - cameraY) * world) + (_viewport.Y / 2.0);
        if (top >= _viewport.Y + margin || top + size <= -margin)
        {
            return false;
        }

        double left = (((item.Owner.X / count) - cameraX) * world) + (_viewport.X / 2.0);
        double first = Math.Floor((-margin - size - left) / world) + 1;
        double last = Math.Ceiling((_viewport.X + margin - left) / world) - 1;
        double total = last - first + 1;
        if (total <= 0)
        {
            return false;
        }

        if (!double.IsFinite(total) || total > int.MaxValue || total > _options.MaxRecordingCpuBytes / 256)
        {
            throw new InvalidOperationException("Map world repetition exceeds the recording reservation before allocation.");
        }

        copies = (int)total;
        placement = new(left + (first * world), top, size, world, first);
        return true;
    }

    private void ValidateRecordingBudget(List<DrawItem> items)
    {
        long remaining = _options.MaxRecordingCpuBytes;
        long labelCandidates = 0;
        foreach (MapStyleLayer paint in _style.Layers)
        {
            foreach (DrawItem item in items)
            {
                Entry entry = item.Entry;
                if (!TryPlacement(item, paint, out _, out int copies))
                {
                    continue;
                }

                if (DrawingPass(paint, out PassKey retainedPass) && TryGetDrawing(new(entry.Lease!.Value, retainedPass, 0, default), out _))
                {
                    long referenceCharge = copies * 256L;
                    if (referenceCharge > remaining)
                    {
                        throw new InvalidOperationException("Map reference placements exceed the CPU recording reservation.");
                    }

                    remaining -= referenceCharge;
                    continue;
                }

                RecordingCost cost;
                if (!entry.RecordingCosts.TryGetValue(paint, out cost) || cost.Zoom != Camera.Zoom || paint.Dash is not null)
                {
                    long previousBytes = entry.RecordingCosts.TryGetValue(paint, out RecordingCost previous) ? previous.MetadataBytes : 0;
                    long available = LegacyDrawingLimit - _drawingCpuBytes - _drawingReservedBytes;
                    long budget = Math.Min(Math.Min(16 * 1024 * 1024, _options.MaxRecordingCpuBytes / 4), Math.Max(0, available + previousBytes));
                    cost = ComputeRecordingCost(entry, paint, remaining / copies, budget);
                    if (entry.RecordingCosts.Remove(paint))
                    {
                        _recordingPlanBytes -= previousBytes;
                    }

                    if (paint.Dash is null && budget >= cost.MetadataBytes)
                    {
                        entry.RecordingCosts.Add(paint, cost);
                        _recordingPlanBytes += cost.MetadataBytes;
                    }

                    _drawingCpuBytes = _drawingMemory.EstimatedCpuBytes + _drawingContainerBytes + _recordingPlanBytes;
                }

                labelCandidates = checked(labelCandidates + (cost.Candidates * copies));
                if (labelCandidates > _options.MaxLabelCandidates)
                {
                    throw new InvalidOperationException("Map label candidate reservation exceeded before recording.");
                }

                long perCopy = cost.Bytes;
                long total = checked(perCopy * copies);
                if (total > remaining)
                {
                    throw new InvalidOperationException("Map recording CPU reservation exceeded before allocating paths.");
                }

                remaining -= total;
            }
        }
    }

    private RecordingCost ComputeRecordingCost(Entry entry, MapStyleLayer paint, long remaining, long metadataBudget)
        => ComputeRecordingCost(entry.Lease!.Value, entry.Id, paint, Camera.Zoom, remaining, metadataBudget, _options.MaxLabelCandidates, default);

    private void ClearRecordingCosts(Entry entry)
    {
        long bytes = 0;
        foreach (RecordingCost cost in entry.RecordingCosts.Values)
        {
            bytes += cost.MetadataBytes;
        }

        _recordingPlanBytes -= bytes;
        entry.RecordingCosts.Clear();
        _drawingCpuBytes = _drawingMemory.EstimatedCpuBytes + _drawingContainerBytes + _recordingPlanBytes;
    }

    private readonly record struct RecordingCost(double Zoom, long Bytes, long Candidates, LabelFeatureCandidate[]? Features, long MetadataBytes);

    private readonly record struct DrawItem(Entry Entry, MapTileId Owner);

    private readonly record struct Placement(double Left, double Top, double Size, double World, double First);

    private readonly record struct LabelPreparationLayerKey(object Scope, MapStyle Style);
}
