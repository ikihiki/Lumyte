using System.Numerics;
using System.Runtime.CompilerServices;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Retains label content independently from camera placement and visibility.</summary>
public sealed partial class MapSession
{
    private static readonly ConditionalWeakTable<MapLabelStyle, GlyphRunStyle2D> _sceneLabelEffects = new();

    private static void UpdateSceneLabel(MapDrawingScene2D drawing, MapDrawingScene2D.LabelKey key, TextLayout2D layout, MapLabelStyle style, Vector2 origin, GlyphPlacement[]? curved, DrawingOffset2D worldOrigin, int order, HashSet<MapDrawingScene2D.LabelKey> activeLabels, HashSet<MapDrawingScene2D.TileKey> activeTiles)
    {
        DrawingViewport2D viewport = drawing.LabelViewports[key.Pass];
        Matrix3x2[]? local = null;
        if (curved is not null)
        {
            local = curved.Select(glyph => glyph.Transform).ToArray();
        }

        bool existing = drawing.Labels.TryGetValue(key, out MapDrawingScene2D.Label? label);
        bool changed = !existing || !ReferenceEquals(label!.Layout, layout) || !ReferenceEquals(label.Style, style) || !SamePlacements(label.Placements, local);
        if (changed)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            GlyphRunStyle2D effect = _sceneLabelEffects.GetValue(style, value => new() { HaloWidth = value.HaloWidth, HaloColor = value.HaloColor });
            GlyphRun2D? textRun = null;
            DrawList2D? textDrawing = null;
            if (drawing.TextContext is { } text && layout.GlyphRun is { } shared)
            {
                if (label is not null && ReferenceEquals(label.Layout, layout) && SamePlacements(label.Placements, local))
                {
                    textRun = label.Run;
                }

                if (textRun is null)
                {
                    textRun = curved is null ? shared : new(shared.Glyphs.Select((glyph, index) => glyph with { Transform = glyph.Transform * local![index] }).ToArray(), shared.Paint);
                }

                text.Prepare(textRun, drawing.TextPhysicalScale, effect);
                if (text.TryGetDrawing(textRun, out textDrawing, drawing.TextPhysicalScale, effect))
                {
                    canvas.DrawContent(textDrawing);
                }
                else if (label?.TextDrawing is { } retained)
                {
                    canvas.DrawContent(retained);
                }
                else
                {
                    Rect2D icon = layout.Bounds;
                    canvas.FillRect(new(icon.X + (icon.Width / 2) - 3, icon.Y + (icon.Height / 2) - 3, 6, 6), style.HaloColor);
                    canvas.FillRect(new(icon.X + (icon.Width / 2) - 2, icon.Y + (icon.Height / 2) - 2, 4, 4), layout.GlyphRun!.Paint);
                }
            }
            else if (curved is null)
            {
                canvas.DrawTextRun(layout, style: effect);
            }
            else if (layout.GlyphRun is { Paint.Root: SolidPaintNode2D })
            {
                var glyphs = new GlyphPlacement2D[curved.Length];
                for (int index = 0; index < glyphs.Length; index++)
                {
                    GlyphPlacement2D glyph = layout.GlyphRun.Glyphs[index];
                    glyphs[index] = glyph with { Transform = glyph.Transform * local![index] };
                }

                canvas.DrawGlyphRun(new(glyphs, layout.GlyphRun.Paint), effect);
            }
            else
            {
                for (int pass = style.HaloWidth > 0 ? 0 : 1; pass < 2; pass++)
                {
                    for (int index = 0; index < curved.Length; index++)
                    {
                        canvas.Save();
                        canvas.ConcatTransform(local![index]);
                        TextGeometry2D glyph = curved[index].Geometry;
                        if (pass == 0)
                        {
                            canvas.StrokePath(glyph.Path, style.HaloColor, new() { Width = style.HaloWidth, Join = LineJoin2D.Round });
                        }
                        else
                        {
                            canvas.FillPath(glyph.Path, glyph.Paint);
                        }

                        canvas.Restore();
                    }
                }
            }

            DrawList2D content = canvas.End();
            long bytes = checked(512L + layout.Geometry.Sum(glyph => 128L + (glyph.Path.Segments.Count * 64L)) + ((local?.Length ?? 0) * 32L));
            long previous = label?.Bytes ?? 0;
            if (bytes > drawing.MaxCpuBytes)
            {
                throw new InvalidOperationException("One map label exceeds its CPU content budget.");
            }

            while (drawing.RetainedCpuBytes - previous > drawing.MaxCpuBytes - bytes)
            {
                if (!EvictSceneLabel(drawing, activeLabels))
                {
                    MapDrawingScene2D.TileKey? victim = drawing.Tiles.Where(pair => !activeTiles.Contains(pair.Key)).OrderBy(pair => pair.Value.LastUse).Select(pair => (MapDrawingScene2D.TileKey?)pair.Key).FirstOrDefault();
                    if (victim is null)
                    {
                        throw new InvalidOperationException("Visible map contents exceed the CPU content budget.");
                    }

                    drawing.Remove(victim.Value);
                }
            }

            DrawingNodeId2D node;
            Rect2D ink = curved is null ? layout.Bounds : PlacementRect(curved);
            float margin = (style.HaloWidth / 2) + 1;
            var bounds = new Rect2D(ink.X - margin, ink.Y - margin, ink.Width + (margin * 2), ink.Height + (margin * 2));
            if (label is null)
            {
                node = viewport.Insert(order, content, bounds);
            }
            else
            {
                node = label.Node;
                viewport.ReplaceContent(node, content, bounds);
            }

            DrawList2D? retainedDrawing = label?.TextDrawing;
            label?.PendingText?.TrySetCanceled();
            label = new(node, layout, style, local, bytes) { TextRevision = drawing.TextContext?.Revision ?? 0, TextScale = drawing.TextPhysicalScale, Run = textRun, TextDrawing = textDrawing ?? retainedDrawing, Bounds = bounds };
            if (textRun is not null && textDrawing is null)
            {
                label.PendingText = new(TaskCreationOptions.RunContinuationsAsynchronously);
                viewport.QueueContent(node, label.PendingText.Task, bounds);
            }

            drawing.Labels[key] = label;
            drawing.RetainedCpuBytes += bytes - previous;
            drawing.LabelContentBuilds++;
        }

        label!.LastUse = ++drawing.Clock;
        label.Origin = new(origin.X, origin.Y);
        drawing.Scene.Move(label.Node, viewport.Node, order);
        viewport.SetWorldOffset(label.Node, worldOrigin);
    }

    private static bool SamePlacements(Matrix3x2[]? first, Matrix3x2[]? second)
    {
        if (first is null || second is null)
        {
            return first is null && second is null;
        }

        return first.AsSpan().SequenceEqual(second);
    }

    private static Rect2D PlacementRect(GlyphPlacement[] placements)
    {
        LabelBox box = PlacementBounds(placements, 0);
        return new((float)box.Left, (float)box.Top, (float)(box.Right - box.Left), (float)(box.Bottom - box.Top));
    }

    private static bool EvictSceneLabel(MapDrawingScene2D drawing, HashSet<MapDrawingScene2D.LabelKey> active)
    {
        MapDrawingScene2D.LabelKey? victim = drawing.Labels.Where(pair => !active.Contains(pair.Key)).OrderBy(pair => pair.Value.LastUse).Select(pair => (MapDrawingScene2D.LabelKey?)pair.Key).FirstOrDefault();
        if (victim is null)
        {
            return false;
        }

        drawing.RemoveLabel(victim.Value);
        return true;
    }

    private bool PrepareSceneText(MapDrawingScene2D drawing, List<DrawItem> items)
    {
        if (drawing.TextContext is not { } text)
        {
            return true;
        }

        bool ready = true;
        _labelCollisions.Clear();
        (double cameraX, double cameraY) = Camera.Project();
        var canvas = new Canvas2D();
        canvas.Begin();
        foreach (MapStyleLayer paint in _style.Layers.Where(paint => paint.Label is not null))
        {
            foreach (DrawItem item in items)
            {
                if (!TryPlacement(item, paint, out Placement placement, out int copies))
                {
                    continue;
                }

                for (int copy = 0; copy < copies; copy++)
                {
                    RecordLabels(
                        canvas,
                        paint,
                        item,
                        placement,
                        copy,
                        cameraX,
                        cameraY,
                        _labelCollisions,
                        (ordinal, layout, style, origin, curved, worldOrigin) =>
                        {
                            if (layout.GlyphRun is not { } shared)
                            {
                                return;
                            }

                            GlyphRun2D run = curved is null ? shared : new(shared.Glyphs.Select((glyph, index) => glyph with { Transform = glyph.Transform * curved[index].Transform }).ToArray(), shared.Paint);
                            GlyphRunStyle2D effect = _sceneLabelEffects.GetValue(style, value => new() { HaloWidth = value.HaloWidth, HaloColor = value.HaloColor });
                            text.Prepare(run, drawing.TextPhysicalScale, effect);
                            ready &= text.TryGetDrawing(run, out _, drawing.TextPhysicalScale, effect);
                        });
                }
            }
        }

        return ready;
    }

    private MapDrawingScene2D.LabelPlanKey[] LabelPlans(List<DrawItem> items)
    {
        var plans = new List<MapDrawingScene2D.LabelPlanKey>();
        for (int pass = 0; pass < _style.Layers.Count; pass++)
        {
            MapStyleLayer paint = _style.Layers[pass];
            if (paint.Label is null)
            {
                continue;
            }

            foreach (DrawItem item in items)
            {
                if (!TryPlacement(item, paint, out Placement placement, out int copies))
                {
                    continue;
                }

                for (int copy = 0; copy < copies; copy++)
                {
                    if (plans.Count >= _options.MaxRecordingCpuBytes / 64)
                    {
                        throw new InvalidOperationException("Label placement metadata exceeds the recording budget.");
                    }

                    plans.Add(new(pass, item.Entry.Lease!.Value, item.Owner, placement.First + copy));
                }
            }
        }

        return plans.ToArray();
    }

    private bool TryReuseSceneLabels(MapDrawingScene2D drawing, MapDrawingScene2D.LabelPlanKey[] plans, double cameraX, double cameraY, double world, HashSet<MapDrawingScene2D.LabelKey> active)
    {
        if (!drawing.ReuseLabelPlacements || drawing.PanCache is not { } cache || cache.Size != _viewport || cache.Zoom != Camera.Zoom || !cache.Plans.AsSpan().SequenceEqual(plans))
        {
            return false;
        }

        double dx = (cache.X - cameraX) * world;
        double dy = (cache.Y - cameraY) * world;

        // All candidates, including collision-rejected ones, keep the same visibility
        // classification. A common translation preserves every pairwise collision.
        // Otherwise perform the complete priority-ordered reference placement.
        if (Math.Abs(dx) + 0.001 >= cache.MarginX || Math.Abs(dy) + 0.001 >= cache.MarginY || cache.Origins.Keys.Any(key => !drawing.Labels.ContainsKey(key)))
        {
            return false;
        }

        foreach ((MapDrawingScene2D.LabelKey key, DrawingOffset2D origin) in cache.Origins)
        {
            MapDrawingScene2D.Label label = drawing.Labels[key];
            label.Origin = new(origin.X + dx, origin.Y + dy);
            label.LastUse = ++drawing.Clock;
            active.Add(key);
        }

        drawing.LabelPlacementReuses++;
        return true;
    }
}
