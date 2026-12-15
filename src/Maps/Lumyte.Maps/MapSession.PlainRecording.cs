using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Keeps static style passes on the reusable tile-local recording path.</summary>
public sealed partial class MapSession
{
    private static bool PlainLayer(MapStyleLayer paint)
        => paint.PlainPolicies && !paint.IsBackground && paint.ResolvePaint is null && !paint.HasFillPattern && !paint.HasLinePattern && paint.LineGradient is null
            && paint.Translation == Vector2.Zero && paint.TranslationExpression is null && paint.LineOffset == 0 && paint.LineOffsetExpression is null
            && paint.LineGapWidth == 0 && paint.LineGapWidthExpression is null && paint.OutlinePaint is null && paint.CircleStrokeWidth == 0
            && paint.CircleBlur == 0 && paint.CircleBlurExpression is null && paint.FillAntialias && paint.FillAntialiasExpression is null
            && paint.FillRoundedCornerDistance == 0 && paint.FillRoundedCornerExpression is null
            && paint.LayerOpacityExpression is null && paint.LayerBlend == CompositeMode2D.SrcOver && paint.CompanionLabel is null
            && paint.Rule?.VisibilityExpression is null && paint.Rule?.SortKeyExpression is null && paint.Rule?.AvoidSymbolEdges != true && paint.Rule?.AvoidSymbolEdgesExpression is null
            && (paint.Label is null || paint.Label.PlainPlacement);

    /// <summary>Records background and globally ordered style passes; no loading or publication occurs.</summary>
    /// <param name="canvas">Already begun canvas. Its transform and clip are restored even on failure.</param>
    private void RecordPlain(DrawingCanvas2D canvas)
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
            PathBuilder2D? pathBuilder = null;
            ValidatePlainRecordingBudget(items);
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
                        (double cameraX, double cameraY) = _cameraCenter;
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
                            (double cameraX, double cameraY) = _cameraCenter;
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
                                            RecordDashed(canvas, feature, layer.Extent, sourcePlacement, paint, 0);
                                            continue;
                                        }

                                        bool local = paint.Paint.Root is SolidPaintNode2D;
                                        pathBuilder ??= new();
                                        Path2D geometry = local ? BuildPath(entry, feature, layer.Extent, sourcePlacement.Size, pathBuilder)
                                            : BuildViewportPath(feature, layer.Extent, sourceLeft, sourceTop, sourcePlacement.Size, pathBuilder);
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

    private void ValidatePlainRecordingBudget(List<DrawItem> items)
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

    private void RecordLabels(DrawingCanvas2D canvas, MapStyleLayer paint, DrawItem item, Placement placement, int copy, double cameraX, double cameraY, LabelCollisionIndex accepted, Action<int, TextLayout2D, MapLabelStyle, Vector2, GlyphPlacement[]?, DrawingOffset2D>? emit = null, Action<LabelBox>? observe = null)
        => PlaceLabels(
            LabelCandidates(item.Entry, paint),
            item.Entry.Id,
            item.Owner,
            paint,
            placement,
            copy,
            cameraX,
            cameraY,
            _viewport,
            _options.MaxLabels,
            accepted,
            emit ?? ((_, layout, style, origin, curved, _) => DrawAcceptedLabel(canvas, layout, style, origin, curved)),
            observe,
            CancellationToken.None);

    private void DrawAcceptedLabel(DrawingCanvas2D canvas, TextLayout2D layout, MapLabelStyle style, Vector2 origin, GlyphPlacement[]? curved)
    {
        canvas.Save();
        try
        {
            if (TryRecordLabelContent(canvas, layout, style, origin, curved))
            {
                return;
            }

            if (curved is not null)
            {
                canvas.ConcatTransform(Matrix3x2.CreateTranslation(origin));
            }

            DrawLabelOutlines(canvas, layout, style, origin, curved);
        }
        finally
        {
            canvas.Restore();
        }
    }
}
