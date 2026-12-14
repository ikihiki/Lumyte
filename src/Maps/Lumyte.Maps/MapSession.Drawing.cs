using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Records immutable adopted map data through the borrowed host canvas.</summary>
public sealed partial class MapSession
{
    private double LabelVisibilityMargin => _style.Layers.Count == 0 ? 0 : _style.Layers.Max(paint => ActiveLabelMargin(paint));

    /// <summary>Records background and globally ordered style passes; no loading or publication occurs.</summary>
    /// <param name="canvas">Already begun canvas. Its transform and clip are restored even on failure.</param>
    public void Record(DrawingCanvas2D canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (_style.Layers.All(PlainLayer))
        {
            RecordPlain(canvas);
            return;
        }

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
            ValidateOpacityLayers(canvas);
            var labelBoxes = new List<LabelBox>();
            canvas.Save();
            try
            {
                canvas.ClipRect(new(0, 0, _viewport.X, _viewport.Y));
                canvas.FillRect(new(0, 0, _viewport.X, _viewport.Y), _style.Background);
                foreach (MapStyleLayer paint in _style.Layers)
                {
                    if (paint.Rule is not null && !paint.Rule.IsVisible(Camera.Zoom))
                    {
                        continue;
                    }

                    float groupOpacity = paint.ResolveLayerOpacity(Camera.Zoom);
                    IOpacityLayerCanvas2D? groupCanvas = groupOpacity == 1 && paint.LayerBlend == CompositeMode2D.SrcOver ? null : (IOpacityLayerCanvas2D)canvas;
                    if (paint.LayerBlend != CompositeMode2D.SrcOver)
                    {
                        ((IBlendLayerCanvas2D)canvas).BeginBlendLayer(new(0, 0, _viewport.X, _viewport.Y), groupOpacity, paint.LayerBlend);
                    }
                    else
                    {
                        groupCanvas?.BeginOpacityLayer(new(0, 0, _viewport.X, _viewport.Y), groupOpacity);
                    }

                    try
                    {
                        if (paint.IsBackground)
                        {
                            if (paint.HasBackgroundPattern)
                            {
                                if (paint.ResolveBackgroundPattern(Camera, _viewport) is { } pattern)
                                {
                                    canvas.FillRect(new(0, 0, _viewport.X, _viewport.Y), pattern);
                                }
                            }
                            else if (paint.ResolveBackgroundColor(Camera.Zoom) is { } backgroundColor)
                            {
                                canvas.FillRect(new(0, 0, _viewport.X, _viewport.Y), backgroundColor);
                            }

                            continue;
                        }

                        MapStyleLayer labelPaint = paint;
                        if (paint.IconTextFitExpression is not null || paint.IconTextFitPaddingExpression is not null)
                        {
                            (MapIconTextFit mode, Vector4 padding) = paint.ResolveIconTextFit(Camera.Zoom);
                            labelPaint = paint.WithIconTextFit(mode, padding);
                        }

                        if (paint.Label is not null)
                        {
                            (double cameraX, double cameraY) = _cameraCenter;
                            double world = 512 * Math.Pow(2, Camera.Zoom);
                            _labelPreparationOrigin ??= (cameraX, cameraY, world);
                            (double originX, double originY, double originWorld) = _labelPreparationOrigin.Value;
                            Matrix3x2 labelView = Matrix3x2.CreateScale((float)(world / originWorld)) * Matrix3x2.CreateTranslation((float)(((originX - cameraX) * world) + (_viewport.X / 2)), (float)(((originY - cameraY) * world) + (_viewport.Y / 2)));
                            canvas.SetPreparationGroup(new LabelPreparationLayerKey(_labelPreparationIdentity, _style), labelView);
                            RecordSymbolPass(canvas, labelPaint, items, labelBoxes);
                            continue;
                        }

                        Vector2 translation = paint.ResolveTranslation(Camera.Zoom);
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
                                canvas.Save();
                                try
                                {
                                    if (DrawingPass(paint, out PassKey preparationPass))
                                    {
                                        canvas.SetPreparationGroup(new DrawingPreparationKey(item.Owner, placement.First + copy, preparationPass), Matrix3x2.CreateScale((float)((right - left) / 512)) * Matrix3x2.CreateTranslation((float)left, (float)placement.Top));
                                    }
                                    else
                                    {
                                        canvas.SetPreparationGroup(null);
                                    }

                                    canvas.ClipOwnershipRect(new Vector2((float)left + translation.X, (float)placement.Top + translation.Y), new Vector2((float)right + translation.X, (float)bottom + translation.Y));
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

                                        foreach (MapTileFeature feature in OrderedGeometryFeatures(layer, paint))
                                        {
                                            if (!Eligible(feature, paint))
                                            {
                                                continue;
                                            }

                                            MapStyleLayer? resolved = paint.Resolve(feature, Camera.Zoom);
                                            if (resolved is null || !Eligible(feature, resolved))
                                            {
                                                continue;
                                            }

                                            MapStyleLayer active = resolved;
                                            double sourceCount = 1 << entry.Id.Zoom;
                                            double sourceX = entry.Id.X + ((placement.First + copy) * sourceCount);
                                            double sourceLeft = (((sourceX / sourceCount) - cameraX) * placement.World) + (_viewport.X / 2.0) + translation.X;
                                            double sourceTop = (((entry.Id.Y / sourceCount) - cameraY) * placement.World) + (_viewport.Y / 2.0) + translation.Y;
                                            Placement sourcePlacement = new(sourceLeft, sourceTop, placement.World / sourceCount, placement.World, 0);
                                            if (active.PointRadius is { } radius)
                                            {
                                                foreach (MapTilePath path in feature.Paths)
                                                {
                                                    foreach (MapPoint point in path.Points)
                                                    {
                                                        var center = new Vector2((float)(sourceLeft + (point.X * sourcePlacement.Size / layer.Extent)), (float)(sourceTop + (point.Y * sourcePlacement.Size / layer.Extent)));
                                                        if (active.CircleBlur > 0)
                                                        {
                                                            canvas.Save();
                                                            try
                                                            {
                                                                canvas.Translate(center);
                                                                canvas.FillCircle(Vector2.Zero, radius + active.CircleStrokeWidth, active.Paint);
                                                            }
                                                            finally
                                                            {
                                                                canvas.Restore();
                                                            }
                                                        }
                                                        else
                                                        {
                                                            if (radius > 0)
                                                            {
                                                                canvas.FillCircle(center, radius, active.Paint);
                                                            }

                                                            if (active.CircleStrokeWidth > 0)
                                                            {
                                                                var ring = new PathBuilder2D();
                                                                AddCircle(ring, center, radius + active.CircleStrokeWidth);
                                                                if (radius > 0)
                                                                {
                                                                    AddCircle(ring, center, radius);
                                                                }

                                                                canvas.FillPath(ring.Build(), active.CircleStrokePaint, FillRule2D.EvenOdd);
                                                            }
                                                        }
                                                    }
                                                }

                                                continue;
                                            }

                                            if (active.Stroke is not null)
                                            {
                                                RecordLine(canvas, feature, layer.Extent, sourcePlacement, active, Camera.Zoom);
                                                continue;
                                            }

                                            Path2D geometry = BuildPath(feature, layer.Extent, sourceLeft, sourcePlacement, active.ResolveLineOffset(feature, Camera.Zoom), entry.Id, active.ResolveFillRoundedCornerDistance(Camera.Zoom));
                                            bool antialias = active.ResolveFillAntialias(Camera.Zoom);
                                            canvas.SetPathAntialias(antialias);
                                            if (active.HasFillPattern)
                                            {
                                                if (active.ResolveFillPattern(feature, Camera, _viewport) is { } fillPattern)
                                                {
                                                    canvas.FillPath(geometry, fillPattern, FillRule2D.NonZero);
                                                }
                                            }
                                            else
                                            {
                                                canvas.FillPath(geometry, active.Paint, FillRule2D.NonZero);
                                            }

                                            if (antialias && active.OutlinePaint is { } outline)
                                            {
                                                canvas.StrokePath(geometry, outline, new StrokeStyle2D { Width = 1 });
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
                    finally
                    {
                        groupCanvas?.EndOpacityLayer();
                    }
                }
            }
            finally
            {
                canvas.Restore();
                LastRecordedLabels = labelBoxes.Count;
            }
        }
        finally
        {
            _entered = false;
        }
    }

    private static void AddCircle(PathBuilder2D path, Vector2 center, float radius)
    {
        float k = radius * 0.55228475f;
        float x = center.X;
        float y = center.Y;
        path.MoveTo(new(x + radius, y));
        path.CubicTo(new(x + radius, y + k), new(x + k, y + radius), new(x, y + radius));
        path.CubicTo(new(x - k, y + radius), new(x - radius, y + k), new(x - radius, y));
        path.CubicTo(new(x - radius, y - k), new(x - k, y - radius), new(x, y - radius));
        path.CubicTo(new(x + k, y - radius), new(x + radius, y - k), new(x + radius, y));
        path.Close();
    }

    private static Vector2 LateralOffset(MapTilePath path, int index, bool closed, float offset)
    {
        if (offset == 0 || path.Points.Length < 2)
        {
            return default;
        }

        Vector2 Normal(int a, int b)
        {
            double dx = (double)path.Points[b].X - path.Points[a].X;
            double dy = (double)path.Points[b].Y - path.Points[a].Y;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            return length > 0 ? new((float)(-dy / length), (float)(dx / length)) : default;
        }

        int count = path.Points.Length;
        Vector2 before = index > 0 ? Normal(index - 1, index) : closed ? Normal(count - 1, 0) : Normal(0, 1);
        Vector2 after = index + 1 < count ? Normal(index, index + 1) : closed ? Normal(count - 1, 0) : before;
        if (before == Vector2.Zero)
        {
            before = after;
        }

        if (after == Vector2.Zero)
        {
            after = before;
        }

        float denominator = 1 + Vector2.Dot(before, after);
        Vector2 miter = denominator > 0.0001f ? (before + after) / denominator : after;
        float magnitude = miter.Length();
        return offset * (magnitude > 4 ? miter * (4 / magnitude) : miter);
    }

    private static Path2D BuildPath(MapTileFeature feature, uint extent, double left, Placement placement, float lineOffset = 0, MapTileId tile = default, double cornerMeters = 0)
    {
        var builder = new PathBuilder2D();
        foreach (MapTilePath path in feature.Paths)
        {
            if (cornerMeters > 0 && feature.GeometryType == MapGeometryType.Polygon)
            {
                MapRoundedFill.Append(builder, path, extent, tile, left, placement.Top, placement.World, cornerMeters);
                continue;
            }

            for (int index = 0; index < path.Points.Length; index++)
            {
                MapPoint point = path.Points[index];
                var position = new Vector2((float)(left + (point.X * placement.Size / extent)), (float)(placement.Top + (point.Y * placement.Size / extent)));
                position += LateralOffset(path, index, feature.GeometryType == MapGeometryType.Polygon, lineOffset);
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

        return builder.Build();
    }

    private static bool CanStroke(MapTileFeature feature, MapStyleLayer paint)
        => feature.GeometryType == MapGeometryType.LineString
            || (feature.GeometryType == MapGeometryType.Polygon
                && (paint.Rule?.GeometryType == MapGeometryType.Polygon || paint.Rule?.IncludePolygonOutlines == true));

    private double ActiveLabelMargin(MapStyleLayer paint)
    {
        if (paint.Rule is not null && !paint.Rule.IsVisible(Camera.Zoom))
        {
            return 0;
        }

        Vector2 translation = paint.ResolveTranslation(Camera.Zoom);
        (MapIconTextFit fit, Vector4 padding) = paint.ResolveIconTextFit(Camera.Zoom);
        double contentMargin = fit != MapIconTextFit.None && paint.Label is { HasFitContent: true } icon
            ? Math.Min(65536, icon.VisibilityMarginAt(Camera.Zoom) + (((paint.CompanionLabel?.VisibilityMarginAt(Camera.Zoom) ?? 0) + padding.X + padding.Y + padding.Z + padding.W) * icon.FitContentExpansion))
            : 0;
        return contentMargin + (fit == MapIconTextFit.None ? 0 : padding.X + padding.Y + padding.Z + padding.W) + Math.Max(Math.Max(paint.Label?.VisibilityMarginAt(Camera.Zoom) ?? 0, paint.CompanionLabel?.VisibilityMarginAt(Camera.Zoom) ?? 0), Math.Max(Math.Abs((double)translation.X), Math.Abs((double)translation.Y)) + (paint.LineGapWidth > 0 || paint.LineGapWidthExpression is not null ? 4096 : 4 * (paint.LineOffsetExpression is null ? Math.Abs(paint.LineOffset) : 512)));
    }

    private bool Eligible(MapTileFeature feature, MapStyleLayer paint)
        => (paint.Rule is null || paint.Rule.Matches(feature, Camera.Zoom)) && (paint.Label is not null
            ? (paint.Label.Placement == MapLabelPlacement.Point ? feature.GeometryType == MapGeometryType.Point
                : paint.Label.Placement == MapLabelPlacement.PolygonInterior ? feature.GeometryType == MapGeometryType.Polygon
                : feature.GeometryType == MapGeometryType.LineString) && (paint.CompanionLabel is null ? paint.Label.TryGet(feature, Camera.Zoom, out _, out _) : EligiblePair(feature, paint))
            : paint.PointRadius is not null
            ? feature.GeometryType == MapGeometryType.Point
            : paint.Stroke is null ? feature.GeometryType == MapGeometryType.Polygon
            : CanStroke(feature, paint));

    private bool EligiblePair(MapTileFeature feature, MapStyleLayer paint)
    {
        bool icon = paint.Label!.TryGet(feature, Camera.Zoom, out _, out _);
        bool text = paint.CompanionLabel!.TryGet(feature, Camera.Zoom, out _, out _);
        return (icon || text) && (icon || paint.ResolveIconOptional(Camera.Zoom)) && (text || paint.ResolveTextOptional(Camera.Zoom));
    }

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

    private void ValidateOpacityLayers(DrawingCanvas2D canvas)
    {
        int count = 0;
        double pixels = 0;
        foreach (MapStyleLayer paint in _style.Layers)
        {
            if (paint.Rule is not null && !paint.Rule.IsVisible(Camera.Zoom))
            {
                continue;
            }

            float opacity = paint.ResolveLayerOpacity(Camera.Zoom);
            if (opacity == 1 && paint.LayerBlend == CompositeMode2D.SrcOver)
            {
                continue;
            }

            pixels += (double)_viewport.X * _viewport.Y;
            if (++count > _options.MaxOpacityLayers || !double.IsFinite(pixels) || pixels > _options.MaxOpacityLayerLogicalPixels)
            {
                throw new InvalidOperationException("Whole-layer opacity exceeds its logical recording capacity.");
            }

            if (paint.LayerBlend != CompositeMode2D.SrcOver && canvas is not IBlendLayerCanvas2D)
            {
                throw new NotSupportedException("Whole-layer blending requires an isolated-blend canvas.");
            }

            if (canvas is not IOpacityLayerCanvas2D)
            {
                throw new NotSupportedException("Whole-layer opacity requires an isolated-opacity canvas, such as RenderGraphCanvas2D.");
            }
        }
    }

    private bool TryPlacement(DrawItem item, MapStyleLayer paint, out Placement placement, out int copies)
    {
        placement = default;
        copies = 0;
        if (paint.Rule is not null && !paint.Rule.IsVisible(Camera.Zoom))
        {
            return false;
        }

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

    private IEnumerable<MapTileFeature> OrderedGeometryFeatures(MapTileLayer layer, MapStyleLayer paint)
    {
        if (!SortsByKey(paint))
        {
            foreach (MapTileFeature feature in layer.Features)
            {
                yield return feature;
            }

            yield break;
        }

        var entries = new (MapTileFeature Feature, double Key, int Index)[layer.Features.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            MapTileFeature feature = layer.Features[i];
            entries[i] = (feature, Eligible(feature, paint) ? paint.Rule!.ResolveSortKey(feature, Camera.Zoom) : 0, i);
        }

        Array.Sort(entries, (a, b) =>
        {
            int result = a.Key.CompareTo(b.Key);
            return result != 0 ? result : a.Index.CompareTo(b.Index);
        });
        foreach ((MapTileFeature Feature, double Key, int Index) entry in entries)
        {
            yield return entry.Feature;
        }
    }

    private void ValidateLabelCamera(MapLabelStyle? label)
    {
        _ = label?.ResolveRotationAlignment(Camera.Zoom);
        if (label?.CollisionPaddingExpression is not { IsFeatureConstant: false })
        {
            _ = label?.ResolveCollisionPadding(Camera.Zoom);
        }

        _ = label?.ResolveRepeatDistance(Camera.Zoom);
        _ = label?.ResolveKeepUpright(Camera.Zoom);
        _ = label?.ResolveMaxAngle(Camera.Zoom);
        _ = label?.ResolveOverlap(Camera.Zoom);
        _ = label?.ResolveIgnorePlacement(Camera.Zoom);
        _ = label?.ResolveScreenTranslation(Camera.Zoom);
        if (label?.PointOffsetExpression is not { IsFeatureConstant: false } && label is { } offsetStyle)
        {
            _ = offsetStyle.ResolvePointOffset(Camera.Zoom);
        }

        if (label?.PointRotationExpression is not { IsFeatureConstant: false })
        {
            _ = label?.ResolvePointRotation(Camera.Zoom);
        }

        bool cameraScale = label?.PointScaleExpression is not { IsFeatureConstant: false };
        if (cameraScale && label?.LineOffsetExpression is not { IsFeatureConstant: false })
        {
            _ = label?.ResolveLineOffset(Camera.Zoom);
        }

        if (cameraScale)
        {
            _ = label?.ResolvePointScale(Camera.Zoom);
        }

        if (cameraScale && label?.SdfHaloBlurExpression is not { IsFeatureConstant: false })
        {
            _ = label?.ResolveSdfHaloBlur(Camera.Zoom);
        }

        if (cameraScale && label?.HaloWidthExpression is not { IsFeatureConstant: false })
        {
            _ = label?.ResolveHaloWidth(Camera.Zoom);
        }

        bool cameraOpacity = label?.OpacityExpression is not { IsFeatureConstant: false };
        if (cameraOpacity)
        {
            _ = label?.ResolveColorOpacity(Camera.Zoom);
        }

        if (cameraOpacity && label?.ColorExpression is not { IsFeatureConstant: false })
        {
            _ = label?.ResolveColor(Camera.Zoom);
        }

        if (cameraOpacity && label?.HaloColorExpression is not { IsFeatureConstant: false })
        {
            _ = label?.ResolveHaloColor(Camera.Zoom);
        }
    }

    private void ValidateRecordingBudget(List<DrawItem> items)
    {
        long remaining = _options.MaxRecordingCpuBytes;
        long labelCandidates = 0;
        foreach (MapStyleLayer paint in _style.Layers)
        {
            if (paint.Rule is not null && !paint.Rule.IsVisible(Camera.Zoom))
            {
                continue;
            }

            _ = paint.Rule?.ResolveAvoidSymbolEdges(Camera.Zoom);
            _ = paint.ResolveIconOptional(Camera.Zoom);
            _ = paint.ResolveTextOptional(Camera.Zoom);
            _ = paint.ResolveFillAntialias(Camera.Zoom);
            if (paint.ResolveLayerOpacity(Camera.Zoom) != 1 || paint.LayerBlend != CompositeMode2D.SrcOver)
            {
                remaining -= paint.LayerBlend == CompositeMode2D.SrcOver ? 4096 : 20480;
                if (remaining < 0)
                {
                    throw new InvalidOperationException("Whole-layer command reservation exceeded.");
                }
            }

            double cornerMeters = paint.ResolveFillRoundedCornerDistance(Camera.Zoom);
            _ = paint.ResolveSymbolZOrder(Camera.Zoom);
            paint.ValidateFlatPitchPolicies(Camera.Zoom);
            if (paint.IsBackground)
            {
                remaining -= paint.HasImageAvailability ? 9216 : 1024;
                if (remaining < 0)
                {
                    throw new InvalidOperationException("Background recording CPU reservation exceeded.");
                }

                if (paint.HasBackgroundPattern)
                {
                    _ = paint.ResolveBackgroundPattern(Camera, _viewport);
                }
                else
                {
                    _ = paint.ResolveBackgroundColor(Camera.Zoom);
                }

                continue;
            }

            _ = paint.ResolveTranslation(Camera.Zoom);
            ValidateLabelCamera(paint.Label);
            ValidateLabelCamera(paint.CompanionLabel);
            if (paint.Label is { IsRigidLineSymbol: true } icon && paint.CompanionLabel is { } text &&
                (icon.ResolveRepeatDistance(Camera.Zoom) != text.ResolveRepeatDistance(Camera.Zoom) || paint.IconTextFit != MapIconTextFit.None))
            {
                throw new InvalidOperationException("Line pairs require matching camera spacing and no icon fitting.");
            }

            long symbolSortEntries = 0;
            foreach (DrawItem item in items)
            {
                Entry entry = item.Entry;
                if (!TryPlacement(item, paint, out Placement gradientPlacement, out int copies))
                {
                    continue;
                }

                long perCopy = 256;
                foreach (MapTileLayer layer in entry.Lease!.Value.Layers)
                {
                    if (layer.Name != paint.SourceLayer)
                    {
                        continue;
                    }

                    if (SortsByKey(paint))
                    {
                        if (layer.Features.Length > 65536)
                        {
                            throw new InvalidOperationException("Geometry sorting exceeds the feature limit.");
                        }

                        perCopy = checked(perCopy + 1024 + (64L * layer.Features.Length));
                    }

                    foreach (MapTileFeature feature in layer.Features)
                    {
                        int imageMembers = (paint.Label?.HasImageAvailability == true ? 1 : 0) + (paint.CompanionLabel?.HasImageAvailability == true ? 1 : 0);
                        if (imageMembers > 0)
                        {
                            // Eligibility/sorting can select before recording; paired anchors can select per point/path.
                            long anchors = feature.Paths.Sum(path => (long)path.Points.Length + 1);
                            perCopy = checked(perCopy + (imageMembers * (16384 + (8192 * (anchors + 1)))));
                            if (perCopy > remaining / copies)
                            {
                                throw new InvalidOperationException("Symbol image selector reservation exceeded before eligibility.");
                            }
                        }

                        if (!Eligible(feature, paint))
                        {
                            continue;
                        }

                        if (paint.Label is not null && SortsByKey(paint))
                        {
                            symbolSortEntries = checked(symbolSortEntries + copies);
                            if (symbolSortEntries > 65536)
                            {
                                throw new InvalidOperationException("Global symbol sorting exceeds the feature-copy capacity.");
                            }

                            perCopy = checked(perCopy + 256);
                        }

                        if (SortsByKey(paint))
                        {
                            _ = paint.Rule!.ResolveSortKey(feature, Camera.Zoom);
                        }

                        MapStyleLayer? active = paint.Resolve(feature, Camera.Zoom);
                        if (active is null || !Eligible(feature, active))
                        {
                            continue;
                        }

                        if (active.HasImageAvailability)
                        {
                            // Two bounded selector evaluations per feature-copy, including resolved-image objects.
                            perCopy = checked(perCopy + 8192);
                            if (perCopy > remaining / copies)
                            {
                                throw new InvalidOperationException("Image selector recording CPU reservation exceeded.");
                            }
                        }

                        if (active.HasFillPattern)
                        {
                            _ = active.ResolveFillPattern(feature, Camera, _viewport);
                        }

                        float lineOffset = active.ResolveLineOffset(feature, Camera.Zoom);
                        float gap = active.ResolveLineGapWidth(feature, Camera.Zoom);
                        double lineEnvelope = Math.Abs(lineOffset) + (gap > 0 ? (gap + active.Stroke!.Width) / 2 : 0) + (active.Stroke?.EdgeSoftness ?? 0);
                        if (active.Label is { } labels)
                        {
                            _ = labels.TryGet(feature, Camera.Zoom, out TextLayout2D? fitIcon, out long labelCharge);
                            TextLayout2D? fitText = null;
                            if (active.CompanionLabel is { } companion && companion.TryGet(feature, Camera.Zoom, out fitText, out long companionCharge))
                            {
                                labelCharge = checked(labelCharge + companionCharge);
                            }

                            if (active.IconTextFit != MapIconTextFit.None && fitIcon is not null && fitText is not null && fitIcon.Geometry.Count > 0 && fitText.Geometry.Count > 0)
                            {
                                int fitCandidates = active.CompanionLabel!.VariableAnchors.Count;
                                bool stretched = StretchSprite(labels, fitIcon) is not null;
                                if (stretched)
                                {
                                    perCopy = checked(perCopy + (65536L * Math.Max(1, fitCandidates)));
                                    if (perCopy > remaining / copies)
                                    {
                                        throw new InvalidOperationException("Map stretch preflight reservation exceeded before allocating slices.");
                                    }
                                }

                                int fitPatches = 1;
                                for (int candidate = 0; candidate < Math.Max(1, fitCandidates); candidate++)
                                {
                                    _ = IconFitTransform(active, fitIcon, fitText, feature, Camera.Zoom, Vector2.Zero, out fitPatches, fitCandidates == 0 ? -1 : candidate);
                                }

                                labelCharge = checked((labelCharge * (stretched ? fitPatches + 1 : 2)) + (stretched ? 65536 + (32L * fitPatches) : 1024));
                            }

                            long vertices = feature.Paths.Sum(path => (long)path.Points.Length);
                            long candidates = labels.Placement == MapLabelPlacement.Point ? vertices
                                : labels.Placement == MapLabelPlacement.PolygonInterior ? 1 : feature.Paths.Length;
                            float repeatDistance = labels.ResolveRepeatDistance(Camera.Zoom);
                            if (repeatDistance > 0)
                            {
                                double sourceSize = (512 * Math.Pow(2, Camera.Zoom)) / (1 << entry.Id.Zoom);
                                double repeats = 0;
                                foreach (MapTilePath path in feature.Paths)
                                {
                                    repeats += 1 + Math.Ceiling(SourceLineLength(path, sourceSize, layer.Extent) / repeatDistance);
                                }

                                if (!double.IsFinite(repeats) || repeats > _options.MaxLabelCandidates)
                                {
                                    throw new InvalidOperationException("Map repeated-label candidate reservation exceeded before recording.");
                                }

                                candidates = (long)repeats;
                            }

                            candidates = checked(candidates * Math.Max(1, Math.Max(labels.VariableAnchors.Count, active.CompanionLabel?.VariableAnchors.Count ?? 0)));
                            labelCandidates = checked(labelCandidates + (candidates * copies * (active.CompanionLabel is null ? 1 : 2)));
                            if (labelCandidates > _options.MaxLabelCandidates)
                            {
                                throw new InvalidOperationException("Map label candidate reservation exceeded before recording.");
                            }

                            if (paint.UsesViewportY(Camera.Zoom))
                            {
                                perCopy = checked(perCopy + (256L * candidates * (paint.CompanionLabel is null ? 1 : 2)));
                            }

                            perCopy = checked(perCopy + (labelCharge * candidates) + (vertices * 128));
                            continue;
                        }

                        long charge = active.CircleBlur > 0 ? 8192 : 1024;
                        if (active.Dash is { } dash)
                        {
                            double size = (512 * Math.Pow(2, Camera.Zoom)) / (1 << entry.Id.Zoom);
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
                                    fragments += 2 + (((Math.Sqrt((dx * dx) + (dy * dy)) * size / layer.Extent) + (8 * lineEnvelope)) / dash.Minimum);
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
                            if (active.LineGradient is not null || active.HasLinePattern)
                            {
                                if (path.Points.Length is < 2 or > 1025)
                                {
                                    throw new InvalidOperationException("Gradient source geometry capacity exceeded.");
                                }

                                charge = checked(charge + 16384 + (256L * path.Points.Length));
                            }

                            if (cornerMeters > 0 && feature.GeometryType == MapGeometryType.Polygon)
                            {
                                if (path.Points.Length > 65536)
                                {
                                    throw new InvalidOperationException("Rounded contour exceeds 65536 input vertices.");
                                }

                                // Normalization, quadratic segments, immutable copies and downstream flattening reserve.
                                charge = checked(charge + (4096L * (path.Points.Length + 1)));
                            }

                            charge = checked(charge + 256 + ((active.PointRadius is null ? 192L : active.CircleBlur > 0 ? 8192L : 2048L) * (path.Points.Length + 1)));
                        }

                        if (active.Stroke is { EdgeSoftness: > 0 })
                        {
                            // Sixteen whole-stroke masks plus weighted-union instruction overhead.
                            charge = checked((charge * 16) + 16384);
                        }

                        if (active.OutlinePaint is not null || active.CircleStrokeWidth > 0 || gap > 0)
                        {
                            charge = checked(charge * 2);
                        }

                        perCopy = checked(perCopy + charge);
                    }
                }

                long total = checked(perCopy * copies);
                if (total > remaining)
                {
                    throw new InvalidOperationException("Map recording CPU reservation exceeded before allocating paths.");
                }

                remaining -= total;
                ValidateGradientRecords(item, paint, gradientPlacement, copies);
                ValidateLinePatternRecords(item, paint, gradientPlacement, copies);
            }
        }
    }

    private readonly record struct DrawItem(Entry Entry, MapTileId Owner);

    private readonly record struct Placement(double Left, double Top, double Size, double World, double First);
}
