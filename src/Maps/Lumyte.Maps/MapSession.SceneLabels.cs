using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Retains label content independently from camera placement and visibility.</summary>
public sealed partial class MapSession
{
    private static void UpdateSceneLabel(MapDrawingScene2D drawing, ScenePlannedLabel planned, Vector2 origin, int order, HashSet<MapDrawingScene2D.LabelKey> activeLabels, HashSet<MapDrawingScene2D.TileKey> activeTiles)
    {
        MapDrawingScene2D.LabelKey key = planned.Key;
        TextLayout2D layout = planned.Layout;
        MapLabelStyle style = planned.Style;
        GlyphPlacement[]? curved = planned.Curved;
        DrawingViewport2D viewport = drawing.LabelViewports[key.Pass];
        drawing.Labels.TryGetValue(key, out MapDrawingScene2D.Label? label);
        bool sameLayout = label is not null && ReferenceEquals(label.Layout, layout) && SamePlacements(label.Placements, curved);
        bool changed = label is null || !sameLayout || !ReferenceEquals(label.Style, style)
            || (drawing.RequireCompleteViewport && (!ReferenceEquals(label.TextOwner, drawing.TextContext) || label.TextScale != drawing.TextPhysicalScale));
        if (changed)
        {
            Matrix3x2[]? local = sameLayout ? label!.Placements : null;
            if (!sameLayout && curved is not null)
            {
                local = new Matrix3x2[curved.Length];
                for (int index = 0; index < curved.Length; index++)
                {
                    local[index] = curved[index].Transform;
                }
            }

            var canvas = new Canvas2D();
            canvas.Begin();
            GlyphRunStyle2D effect = style.Effect;
            GlyphRun2D? textRun = null;
            DrawList2D? textDrawing = null;
            if (drawing.TextContext is { } text && layout.GlyphRun is not null)
            {
                if (sameLayout)
                {
                    textRun = label!.Run;
                }

                textRun ??= planned.GetDrawingRun()!;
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
            else
            {
                RecordSceneVectorLabel(canvas, planned);
            }

            if (textRun is not null && textDrawing is null)
            {
                drawing.TextContext!.Prepare(textRun, drawing.TextPhysicalScale, effect);
            }

            DrawList2D content = canvas.End();
            long bytes = 512L + ((local?.Length ?? 0) * 32L);
            for (int index = 0; index < layout.Geometry.Count; index++)
            {
                bytes = checked(bytes + 128L + (layout.Geometry[index].Path.Segments.Count * 64L));
            }

            long previous = label?.Bytes ?? 0;
            if (bytes > drawing.ContentBudget)
            {
                throw new InvalidOperationException("One map label exceeds its CPU content budget.");
            }

            while (drawing.RetainedCpuBytes - previous > drawing.ContentBudget - bytes)
            {
                if (!EvictSceneLabel(drawing, activeLabels) && !EvictSceneTile(drawing, activeTiles))
                {
                    throw new InvalidOperationException("Visible map contents exceed the CPU content budget.");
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
            label = new(node, layout, style, local, bytes) { TextOwner = drawing.TextContext, TextScale = drawing.TextPhysicalScale, Run = textRun, TextDrawing = textDrawing ?? retainedDrawing, Bounds = bounds };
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
        viewport.SetWorldOffset(label.Node, planned.WorldOrigin);
    }

    private static bool SamePlacements(Matrix3x2[]? first, GlyphPlacement[]? second)
    {
        if (first is null || second is null)
        {
            return first is null && second is null;
        }

        if (first.Length != second.Length)
        {
            return false;
        }

        for (int index = 0; index < first.Length; index++)
        {
            if (!first[index].Equals(second[index].Transform))
            {
                return false;
            }
        }

        return true;
    }

    private static Rect2D PlacementRect(GlyphPlacement[] placements)
    {
        LabelBox box = PlacementBounds(placements, 0);
        return new((float)box.Left, (float)box.Top, (float)(box.Right - box.Left), (float)(box.Bottom - box.Top));
    }

    private static void RecordSceneVectorLabel(Canvas2D canvas, ScenePlannedLabel label)
    {
        if (label.Curved is not { } curved)
        {
            canvas.DrawTextRun(label.Layout, style: label.Style.Effect);
        }
        else if (label.Layout.GlyphRun is { Paint.Root: SolidPaintNode2D })
        {
            canvas.DrawGlyphRun(label.GetDrawingRun()!, label.Style.Effect);
        }
        else
        {
            DrawLabelOutlines(canvas, label.Layout, label.Style, default, curved);
        }
    }

    private static bool EvictSceneLabel(MapDrawingScene2D drawing, HashSet<MapDrawingScene2D.LabelKey> active)
    {
        MapDrawingScene2D.LabelKey? victim = null;
        long oldest = long.MaxValue;
        foreach ((MapDrawingScene2D.LabelKey key, MapDrawingScene2D.Label label) in drawing.Labels)
        {
            if ((victim is null || label.LastUse < oldest) && !active.Contains(key))
            {
                victim = key;
                oldest = label.LastUse;
            }
        }

        if (victim is null)
        {
            return false;
        }

        drawing.RemoveLabel(victim.Value);
        return true;
    }

    private static bool PrepareSceneText(MapDrawingScene2D drawing, ScenePlan plan)
    {
        if (drawing.TextContext is not { } text)
        {
            return true;
        }

        int pending = 0;
        foreach (ScenePlannedLabel label in plan.Labels.Labels)
        {
            if (label.GetDrawingRun() is not { } run)
            {
                continue;
            }

            GlyphRunStyle2D effect = label.Style.Effect;
            if (!text.TryGetDrawing(run, out _, drawing.TextPhysicalScale, effect))
            {
                text.Prepare(run, drawing.TextPhysicalScale, effect);
                pending++;
            }
        }

        drawing.PendingViewportTextLabels = pending;
        return pending == 0;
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
        if (Math.Abs(dx) + 0.001 >= cache.MarginX || Math.Abs(dy) + 0.001 >= cache.MarginY)
        {
            return false;
        }

        foreach (MapDrawingScene2D.LabelKey key in cache.Origins.Keys)
        {
            if (!drawing.Labels.ContainsKey(key))
            {
                return false;
            }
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
