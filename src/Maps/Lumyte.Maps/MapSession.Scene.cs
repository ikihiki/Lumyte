using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps;

/// <summary>Publishes immutable tile-local content into the standard retained viewport path.</summary>
public sealed partial class MapSession
{
    private const int MaxPooledPathSegments = 128 * 1024;

    // One idle builder can cover consecutive layers and tiles. Concurrent recordings
    // take exclusive ownership or allocate their own, and only snapshots escape.
    private static PathBuilder2D? _spareScenePathBuilder;

    internal void UpdateDrawingScene(MapDrawingScene2D drawing)
    {
        Enter(false);
        try
        {
            drawing.RequestedSize = _viewport;
            CollectSceneBuilds();
            if (drawing.Revision == DisplayRevision)
            {
                return;
            }

            drawing.PendingViewportTextLabels = 0;
            if (drawing.RequireCompleteViewport && !CompleteVisibleTileDemand())
            {
                FollowPreparedScene(drawing);
                return;
            }

            List<DrawItem> items = GetDrawItems();
            if (!TryPrepareDrawingScene(drawing, items, out ScenePlan? prepared))
            {
                FollowPreparedScene(drawing);
                return;
            }

            ScenePlan plan = prepared!;
            if (drawing.RequireCompleteViewport)
            {
                if (drawing.PendingMapPreparations != 0 || !PrepareSceneText(drawing, plan))
                {
                    FollowPreparedScene(drawing);
                    return;
                }
            }
            else if (ReferenceEquals(drawing.Style, _style) && drawing.Zoom != Camera.Zoom && (ReadyVisibleTiles == 0 || !PrepareSceneText(drawing, plan))
                && drawing.Tiles.Count != 0)
            {
                FollowPreparedScene(drawing);
                return;
            }

            bool reset = !ReferenceEquals(drawing.Style, _style) || drawing.Zoom != Camera.Zoom;
            if (reset)
            {
                drawing.ClearPanCache();
                foreach (MapDrawingScene2D.LabelKey key in drawing.Labels.Keys.ToArray())
                {
                    drawing.RemoveLabel(key);
                }

                foreach (MapDrawingScene2D.TileKey key in drawing.Tiles.Keys.ToArray())
                {
                    drawing.Remove(key);
                }

                foreach (DrawingViewport2D viewport in drawing.Viewports)
                {
                    drawing.Scene.Remove(viewport.Node);
                }

                foreach (DrawingNodeId2D overlay in drawing.Overlays)
                {
                    drawing.Scene.Remove(overlay);
                }

                drawing.RetainedCpuBytes -= drawing.OverlayBytes.Values.Sum();
                drawing.OverlayBytes.Clear();
                drawing.Viewports.Clear();
                drawing.Overlays.Clear();
                drawing.LabelViewports.Clear();
                drawing.Style = _style;
                drawing.Zoom = Camera.Zoom;
            }

            Rect2D bounds = new(0, 0, _viewport.X, _viewport.Y);
            var background = new Canvas2D();
            background.Begin();
            background.FillRect(bounds, _style.Background);
            if (drawing.Background is { } previous)
            {
                if (reset || drawing.Size != _viewport)
                {
                    drawing.Scene.ReplaceContent(previous, background.End());
                }
            }
            else
            {
                drawing.Background = drawing.Scene.Insert(drawing.Node, 0, background.End());
            }

            drawing.Size = _viewport;
            (double cameraX, double cameraY) = Camera.Project();
            double world = 512 * Math.Pow(2, Camera.Zoom);
            var camera = new DrawingCamera2D((cameraX * world) - (_viewport.X / 2.0), (cameraY * world) - (_viewport.Y / 2.0), 1);
            var active = new HashSet<MapDrawingScene2D.TileKey>();
            for (int pass = 0; pass < _style.Layers.Count; pass++)
            {
                MapStyleLayer paint = _style.Layers[pass];
                if (paint.Label is not null || paint.Paint.Root is not SolidPaintNode2D)
                {
                    continue;
                }

                foreach (DrawItem item in items)
                {
                    if (TryPlacement(item, paint, out Placement placement, out int copies))
                    {
                        for (int copy = 0; copy < copies; copy++)
                        {
                            active.Add(new(pass, item.Owner, placement.First + copy));
                        }
                    }
                }
            }

            _labelCollisions.Clear();
            var activeLabels = new HashSet<MapDrawingScene2D.LabelKey>();
            MapDrawingScene2D.LabelPlanKey[] labelPlans = LabelPlans(items);
            bool reuseLabels = (!drawing.RequireCompleteViewport || drawing.PublishedTextConfigurationMatches) && TryReuseSceneLabels(drawing, labelPlans, cameraX, cameraY, world, activeLabels);
            (double planX, double planY) = plan.Camera.Project();
            double labelDx = (planX - cameraX) * world, labelDy = (planY - cameraY) * world;
            double marginX = Math.Max(0, plan.Labels.MarginX - Math.Abs(labelDx)), marginY = Math.Max(0, plan.Labels.MarginY - Math.Abs(labelDy));
            ILookup<MapDrawingScene2D.LabelPlanKey, ScenePlannedLabel> plannedLabels = plan.Labels.Labels.ToLookup(label => new MapDrawingScene2D.LabelPlanKey(label.Key.Pass, label.Key.Source, label.Key.Owner, label.Key.Copy));
            if (!reuseLabels)
            {
                drawing.ClearPanCache();
            }

            for (int pass = 0; pass < _style.Layers.Count; pass++)
            {
                MapStyleLayer paint = _style.Layers[pass];
                if (reset)
                {
                    drawing.Viewports.Add(drawing.Scene.AddViewport(drawing.Node, 1 + (pass * 2), bounds));
                    if (paint.Label is not null)
                    {
                        DrawingViewport2D labels = drawing.Scene.AddViewport(drawing.Node, 2 + (pass * 2), bounds);
                        drawing.LabelViewports.Add(pass, labels);
                        drawing.Overlays.Add(labels.Node);
                    }
                    else
                    {
                        drawing.Overlays.Add(drawing.Scene.Insert(drawing.Node, 2 + (pass * 2), SceneEmptyContent()));
                    }
                }

                DrawingViewport2D viewport = drawing.Viewports[pass];
                viewport.SetBounds(bounds);
                viewport.SetCamera(camera);
                drawing.Scene.SetTransform(drawing.Overlays[pass], Matrix3x2.Identity);
                if (drawing.LabelViewports.TryGetValue(pass, out DrawingViewport2D? labelViewport))
                {
                    labelViewport.SetBounds(bounds);
                    labelViewport.SetCamera(camera);
                }

                int labelOrder = 0;
                long overlayBytes = 0;
                var overlay = new Canvas2D();
                overlay.Begin();
                overlay.ClipRect(bounds);
                foreach (DrawItem item in items)
                {
                    if (!TryPlacement(item, paint, out Placement placement, out int copies))
                    {
                        continue;
                    }

                    for (int copy = 0; copy < copies; copy++)
                    {
                        if (paint.Label is not null)
                        {
                            if (reuseLabels)
                            {
                                continue;
                            }

                            var labelPlanKey = new MapDrawingScene2D.LabelPlanKey(pass, item.Entry.Lease!.Value, item.Owner, placement.First + copy);
                            foreach (ScenePlannedLabel label in plannedLabels[labelPlanKey])
                            {
                                activeLabels.Add(label.Key);
                                Vector2 origin = label.Origin + new Vector2((float)labelDx, (float)labelDy);
                                UpdateSceneLabel(drawing, label, origin, labelOrder++, activeLabels, active);
                            }

                            continue;
                        }

                        double repetition = placement.First + copy;
                        double sourceCount = 1 << item.Entry.Id.Zoom;
                        double size = world / sourceCount;
                        double sourceX = ((item.Entry.Id.X / sourceCount) + repetition) * world;
                        double sourceY = item.Entry.Id.Y / sourceCount * world;
                        if (paint.Paint.Root is not SolidPaintNode2D)
                        {
                            overlayBytes = checked(overlayBytes + plan.Contents[new(item.Entry.Lease!.Value, paint)].Cost.Bytes);
                            double screenOwnerCount = 1 << item.Owner.Zoom;
                            double ownerLeft = (((item.Owner.X / screenOwnerCount) + repetition) * world) - camera.OriginX;
                            double ownerTop = (item.Owner.Y / screenOwnerCount * world) - camera.OriginY;
                            overlay.Save();
                            overlay.ClipOwnershipRect(new((float)ownerLeft, (float)ownerTop), new((float)(ownerLeft + (world / screenOwnerCount)), (float)(ownerTop + (world / screenOwnerCount))));
                            overlay.DrawContent(plan.Overlays[new(pass, item.Owner, repetition)], Matrix3x2.CreateTranslation((float)labelDx, (float)labelDy));
                            overlay.Restore();
                            continue;
                        }

                        var key = new MapDrawingScene2D.TileKey(pass, item.Owner, repetition);
                        active.Add(key);
                        MapTileContent source = item.Entry.Lease!.Value;
                        if (drawing.Tiles.TryGetValue(key, out MapDrawingScene2D.Tile? tile) && ReferenceEquals(tile.Source, source))
                        {
                            tile.LastUse = ++drawing.Clock;
                            continue;
                        }

                        double ownerCount = 1 << item.Owner.Zoom;
                        float ownerSize = (float)(world / ownerCount);
                        var localBounds = new Rect2D((float)((item.Owner.X / ownerCount * world) - (item.Entry.Id.X / sourceCount * world)), (float)((item.Owner.Y / ownerCount * world) - sourceY), ownerSize, ownerSize);
                        SceneContent preparedContent = plan.Contents[new(source, paint)];
                        DrawList2D content = preparedContent.Content!;
                        long bytes = preparedContent.Bytes;
                        if (bytes > drawing.ContentBudget)
                        {
                            throw new InvalidOperationException("One map scene tile exceeds its CPU content budget.");
                        }

                        if (tile is not null)
                        {
                            drawing.Remove(key);
                        }

                        while (drawing.RetainedCpuBytes > drawing.ContentBudget - bytes)
                        {
                            if (!EvictSceneTile(drawing, active) && !EvictSceneLabel(drawing, activeLabels))
                            {
                                throw new InvalidOperationException("Visible map scene contents exceed the CPU content budget.");
                            }
                        }

                        int index = drawing.Tiles.Keys.Count(existing => existing.Pass == pass);
                        DrawingNodeId2D node = viewport.Insert(index, content, localBounds);
                        viewport.SetWorldOffset(node, new(sourceX, sourceY));
                        drawing.Scene.SetClip(node, SceneRectangle(localBounds));
                        drawing.Tiles.Add(key, new(node, source, content, bytes) { LastUse = ++drawing.Clock });
                        drawing.RetainedCpuBytes += bytes;
                        drawing.ContentBuilds++;
                    }
                }

                if (paint.Label is null)
                {
                    long previousOverlayBytes = drawing.OverlayBytes.GetValueOrDefault(pass);
                    if (overlayBytes > drawing.ContentBudget)
                    {
                        throw new InvalidOperationException("One map overlay exceeds its CPU content budget.");
                    }

                    while (drawing.RetainedCpuBytes - previousOverlayBytes > drawing.ContentBudget - overlayBytes)
                    {
                        if (!EvictSceneTile(drawing, active) && !EvictSceneLabel(drawing, activeLabels))
                        {
                            throw new InvalidOperationException("Visible map overlays exceed the CPU content budget.");
                        }
                    }

                    drawing.Scene.ReplaceContent(drawing.Overlays[pass], overlay.End());
                    drawing.RetainedCpuBytes += overlayBytes - previousOverlayBytes;
                    if (overlayBytes == 0)
                    {
                        drawing.OverlayBytes.Remove(pass);
                    }
                    else
                    {
                        drawing.OverlayBytes[pass] = overlayBytes;
                    }
                }
            }

            foreach ((MapDrawingScene2D.LabelKey key, MapDrawingScene2D.Label label) in drawing.Labels)
            {
                label.Visible = activeLabels.Contains(key);
                drawing.Scene.SetVisible(label.Node, label.Visible);
            }

            var live = new HashSet<MapTileContent>(_entries.Where(entry => entry.Lease is not null && !entry.Retiring && (!_spatial || IsCurrent(entry))).Select(entry => entry.Lease!.Value), ReferenceEqualityComparer.Instance);
            foreach (MapDrawingScene2D.LabelKey key in drawing.Labels.Keys.Where(key => !live.Contains(key.Source)).ToArray())
            {
                drawing.RemoveLabel(key);
            }

            foreach (MapDrawingScene2D.TileKey key in drawing.Tiles.Where(pair => !live.Contains(pair.Value.Source)).Select(pair => pair.Key).ToArray())
            {
                drawing.Remove(key);
            }

            if (!reuseLabels)
            {
                long bytes = 256L + (labelPlans.Length * 64L) + (activeLabels.Count * 128L);
                if (bytes <= drawing.ContentBudget - drawing.RetainedCpuBytes && activeLabels.All(drawing.Labels.ContainsKey))
                {
                    var origins = activeLabels.ToDictionary(key => key, key => drawing.Labels[key].Origin);
                    drawing.PanCache = new(_viewport, Camera.Zoom, cameraX, cameraY, marginX, marginY, labelPlans, origins, bytes);
                    drawing.RetainedCpuBytes += bytes;
                }
            }

            LastRecordedLabels = activeLabels.Count;
            drawing.PublishedCamera = Camera;
            drawing.Revision = drawing.PendingMapPreparations == 0 ? DisplayRevision : null;
        }
        finally
        {
            _entered = false;
        }
    }

    private static DrawList2D SceneEmptyContent()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        return canvas.End();
    }

    private static Path2D SceneRectangle(Rect2D bounds)
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(bounds.X, bounds.Y));
        path.LineTo(new(bounds.X + bounds.Width, bounds.Y));
        path.LineTo(new(bounds.X + bounds.Width, bounds.Y + bounds.Height));
        path.LineTo(new(bounds.X, bounds.Y + bounds.Height));
        path.Close();
        return path.Build();
    }

    private static bool EvictSceneTile(MapDrawingScene2D drawing, HashSet<MapDrawingScene2D.TileKey> active)
    {
        MapDrawingScene2D.TileKey? victim = null;
        long oldest = long.MaxValue;
        foreach ((MapDrawingScene2D.TileKey key, MapDrawingScene2D.Tile tile) in drawing.Tiles)
        {
            if ((victim is null || tile.LastUse < oldest) && !active.Contains(key))
            {
                victim = key;
                oldest = tile.LastUse;
            }
        }

        if (victim is null)
        {
            return false;
        }

        drawing.Remove(victim.Value);
        return true;
    }

    private static DrawList2D RecordSceneTile(
        MapTileContent source,
        MapStyleLayer paint,
        double zoom,
        double size,
        out long bytes,
        CancellationToken cancellationToken,
        double left = 0,
        double top = 0,
        Canvas2D? canvas = null,
        Dictionary<MapTileFeature, (uint Extent, Path2D Path)>? paths = null)
    {
        canvas ??= new();
        canvas.Begin();
        PathBuilder2D? builder = null;
        int largestPath = 0;
        bytes = 256;
        foreach (MapTileLayer layer in source.Layers)
        {
            if (layer.Name != paint.SourceLayer)
            {
                continue;
            }

            foreach (MapTileFeature feature in layer.Features)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Eligible(feature, paint, zoom))
                {
                    continue;
                }

                if (paint.PointRadius is { } radius)
                {
                    foreach (MapTilePath path in feature.Paths)
                    {
                        foreach (MapPoint point in path.Points)
                        {
                            canvas.FillCircle(new((float)(left + (point.X * size / layer.Extent)), (float)(top + (point.Y * size / layer.Extent))), radius, paint.Paint);
                        }
                    }

                    continue;
                }

                if (paint.Dash is not null)
                {
                    RecordDashed(canvas, feature, layer.Extent, new(left, top, size, 0, 0), paint, 0);
                    continue;
                }

                Path2D geometry;
                if (paths is not null && paths.TryGetValue(feature, out (uint Extent, Path2D Path) cached) && cached.Extent == layer.Extent)
                {
                    geometry = cached.Path;
                }
                else
                {
                    builder ??= Interlocked.Exchange(ref _spareScenePathBuilder, null) ?? new PathBuilder2D();
                    geometry = BuildViewportPath(feature, layer.Extent, left, top, size, builder);
                    largestPath = Math.Max(largestPath, geometry.Segments.Count);
                    bytes = checked(bytes + 128);
                    foreach (MapTilePath contour in feature.Paths)
                    {
                        bytes = checked(bytes + ((contour.Points.Length + 2L) * 48));
                    }

                    if (paths is not null)
                    {
                        paths[feature] = (layer.Extent, geometry);
                    }
                }

                if (paint.Stroke is { } stroke)
                {
                    canvas.StrokePath(geometry, paint.Paint, stroke);
                }
                else
                {
                    canvas.FillPath(geometry, paint.Paint);
                }
            }
        }

        DrawList2D content = canvas.End();

        // Keep at most one idle backing array (about 3.5 MiB). A failed recording
        // or an unusually large contour simply leaves its builder to the GC.
        if (builder is not null && largestPath <= MaxPooledPathSegments)
        {
            builder.Clear();
            Interlocked.CompareExchange(ref _spareScenePathBuilder, builder, null);
        }

        bytes = checked(bytes + 512 + (content.Count * 512L));
        return content;
    }

    private bool CompleteVisibleTileDemand()
    {
        if (!_spatial)
        {
            return _entries.All(entry => !IsVisible(entry.Id) || (!entry.Retiring && entry.Lease is not null));
        }

        List<MapTileId> visible = SelectVisible(out bool overflow);
        return !overflow && ReadyVisibleTiles == visible.Count;
    }

    private void FollowPreparedScene(MapDrawingScene2D drawing)
    {
        if (drawing.PublishedCamera is not { } published)
        {
            return;
        }

        double previousWorld = 512 * Math.Pow(2, drawing.Zoom);
        double scale = Math.Pow(2, Camera.Zoom - drawing.Zoom);
        (double x, double y) = Camera.Project();
        var camera = new DrawingCamera2D((x * previousWorld) - (_viewport.X / (2 * scale)), (y * previousWorld) - (_viewport.Y / (2 * scale)), scale);
        foreach (DrawingViewport2D retained in drawing.Viewports.Concat(drawing.LabelViewports.Values))
        {
            retained.SetBounds(new(0, 0, _viewport.X, _viewport.Y));
            retained.SetCamera(camera);
        }

        (double oldX, double oldY) = published.Project();
        Matrix3x2 placement = Matrix3x2.CreateScale((float)scale) * Matrix3x2.CreateTranslation(
            (float)(((oldX - x) * previousWorld * scale) + ((_viewport.X - (drawing.Size.X * scale)) / 2)),
            (float)(((oldY - y) * previousWorld * scale) + ((_viewport.Y - (drawing.Size.Y * scale)) / 2)));
        for (int pass = 0; pass < drawing.Overlays.Count; pass++)
        {
            if (!drawing.LabelViewports.ContainsKey(pass))
            {
                drawing.Scene.SetTransform(drawing.Overlays[pass], placement);
            }
        }
    }
}
