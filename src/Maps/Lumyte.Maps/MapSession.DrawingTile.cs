using System.Buffers;
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Resources;
using Lumyte.Virtualization;

namespace Lumyte.Maps;

/// <summary>Prepares a source tile independently of the view and neighboring tiles.</summary>
public sealed partial class MapSession
{
    internal const long MaxDrawingTileBytes = 256L * 1024 * 1024;
    private const long TileSceneBytes = 4096;

    /// <summary>Records geometry and complete text in source-tile coordinates.</summary>
    /// <param name="id">Exact source tile identifier.</param>
    /// <param name="content">Decoded tile content held by the caller.</param>
    /// <param name="style">Painter order and label layouts prepared for this tile.</param>
    /// <param name="zoom">Display zoom used for map geometry and label placement.</param>
    /// <param name="physicalScale">Logical-to-physical text scale.</param>
    /// <param name="text">The borrowed owner of text drawing assets.</param>
    /// <param name="cancellationToken">Cancels preparation of this tile.</param>
    /// <returns>An owned scene and the number of accepted labels.</returns>
    /// <remarks>The caller serializes access to the borrowed text context. The resulting scene owns references to its drawing packets.</remarks>
    public static async ValueTask<(DrawingScene2D Scene, int Labels)> PrepareDrawingTileAsync(
        MapTileId id, MapTileContent content, MapStyle style, double zoom, float physicalScale, TextDrawingContext2D text, CancellationToken cancellationToken = default)
    {
        (DrawingScene2D scene, int labels, _) = await PrepareDrawingTileWithCostAsync(id, content, style, zoom, physicalScale, text, cancellationToken).ConfigureAwait(false);
        return (scene, labels);
    }

    /// <inheritdoc cref="PrepareDrawingTileAsync"/>
    /// <returns>The owned scene, accepted labels and estimated retained command bytes, excluding the shared text atlas.</returns>
    public static async ValueTask<(DrawingScene2D Scene, int Labels, long CpuBytes)> PrepareDrawingTileWithCostAsync(
        MapTileId id, MapTileContent content, MapStyle style, double zoom, float physicalScale, TextDrawingContext2D text, CancellationToken cancellationToken = default)
    {
        id = id.Normalize();
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(physicalScale);
        ArgumentOutOfRangeException.ThrowIfLessThan(zoom, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(zoom, 22);
        ArgumentOutOfRangeException.ThrowIfEqual(zoom, double.NaN);
        ArgumentOutOfRangeException.ThrowIfEqual(physicalScale, float.NaN);
        ArgumentOutOfRangeException.ThrowIfEqual(physicalScale, float.PositiveInfinity);

        cancellationToken.ThrowIfCancellationRequested();
        return await RecordDrawingTileAsync(id, content, style.PrepareTile(content, cancellationToken), zoom, physicalScale, text, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Pins the exact adopted tile for work outside the map owner.</summary>
    /// <param name="id">Exact source tile identifier.</param>
    /// <returns>An owned lease or null if this tile has not been adopted.</returns>
    /// <remarks>Call on the map owner. The caller disposes the returned lease after preparation.</remarks>
    public ResourceLease<MapTileContent>? PinDrawingTile(MapTileId id)
    {
        EnsureAvailable();
        id = id.Normalize();
        foreach (Entry entry in _entries)
        {
            if (entry.Id != id || entry.Retiring || entry.Lease is null || (_spatial && !IsCurrent(entry)))
            {
                continue;
            }

            if (entry.Reference is { } reference && reference.TryPin(out ResourceLease<MapTileContent>? lease))
            {
                if (lease.Revision == entry.Lease.Revision)
                {
                    return lease;
                }

                lease.Dispose();
            }

            break;
        }

        return null;
    }

    internal static async ValueTask<(DrawingScene2D Scene, int Labels, long CpuBytes)> RecordDrawingTileAsync(
        MapTileId id,
        MapTileContent content,
        MapStyle style,
        double zoom,
        float physicalScale,
        TextDrawingContext2D text,
        CancellationToken cancellationToken,
        VirtualBuildContext? reservation = null,
        long maxBytes = MaxDrawingTileBytes,
        int maxLabels = 512)
    {
        var budget = new TileCommandBudget(maxBytes, reservation);
        budget.Reserve(TileSceneBytes + 128);
        double world = 512 * Math.Pow(2, zoom);
        int columns = 1 << id.Zoom;
        float size = (float)MapTileLayout.Edge(zoom, id.Zoom);
        var viewport = new Vector2(size);
        var bounds = new Rect2D(0, 0, size, size);
        var placement = new Placement(0, 0, size, world, 0);
        var inputs = new List<SceneLabelInput>(style.Layers.Count);
        for (int pass = 0; pass < style.Layers.Count; pass++)
        {
            MapStyleLayer paint = style.Layers[pass];
            if (paint.Label is not null)
            {
                inputs.Add(new(pass, content, id, id, paint, placement, 1, null, zoom));
            }
        }

        SceneLabelPlan labels = BuildSceneLabelPlan(
            inputs,
            viewport,
            (id.X + 0.5) / columns,
            (id.Y + 0.5) / columns,
            maxLabels,
            maxBytes - TileSceneBytes,
            cancellationToken,
            containLabels: true,
            tileBudget: budget);
        using TextDrawingBatch2D? batch = labels.Labels.Count == 0 ? null : text.BeginPreparationBatch();
        foreach (ScenePlannedLabel label in labels.Labels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (label.GetDrawingRun() is { } run)
            {
                if (batch!.Prepare(run, physicalScale, label.Style.Effect) == TextDrawingAdmission2D.QueueFull)
                {
                    // Leave overflow to the per-run lookup during recording.
                    break;
                }
            }
        }

        // Worker completion order must not split one label pass into many scene nodes.
        // A small queue can still require additional batches during recording.
        if (batch is not null)
        {
            await batch.CompleteAsync(cancellationToken).ConfigureAwait(false);
        }

        var scene = new DrawingScene2D();
        try
        {
            DrawingViewport2D layer = scene.AddViewport(scene.Root, 0, bounds);
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(bounds, style.Background);
            layer.Insert(0, canvas.End(), bounds);
            int order = 1;
            long retained = labels.Bytes + TileSceneBytes;

            // Placement visits passes in painter order. Consume each consecutive run directly.
            int nextLabel = 0;
            Dictionary<MapTileFeature, (uint Extent, Path2D Path)>? paths = null;
            for (int pass = 0; pass < style.Layers.Count; pass++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                MapStyleLayer paint = style.Layers[pass];
                if (paint.Label is null)
                {
                    RecordingCost cost = ComputeRecordingCost(content, id, paint, zoom, maxBytes - retained, 0, maxLabels, cancellationToken);
                    budget.Reserve(checked(retained + cost.Bytes + 512));

                    // Consecutive passes such as road casing and interior share tile coordinates.
                    // Keep the index only for that layer. Paint and eligibility stay per pass.
                    bool shareNext = pass + 1 < style.Layers.Count && style.Layers[pass + 1] is { Label: null } next && next.SourceLayer == paint.SourceLayer;
                    if (shareNext)
                    {
                        paths ??= new(ReferenceEqualityComparer.Instance);
                    }

                    DrawList2D geometry = RecordSceneTile(content, paint, zoom, size, out long bytes, cancellationToken, canvas: canvas, paths: paths);
                    if (!shareNext)
                    {
                        paths = null;
                    }

                    retained = checked(retained + bytes);
                    budget.Reserve(retained);

                    if (geometry.Count != 0)
                    {
                        layer.Insert(order++, geometry, bounds);
                    }

                    continue;
                }

                while (nextLabel < labels.Labels.Count && labels.Labels[nextLabel].Key.Pass == pass)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ScenePlannedLabel first = labels.Labels[nextLabel];
                    DrawList2D? drawing = null;
                    if (first.GetDrawingRun() is { } run && !text.TryGetDrawing(run, out drawing, physicalScale, first.Style.Effect))
                    {
                        drawing = await text.GetDrawingAsync(run, physicalScale, first.Style.Effect, cancellationToken).ConfigureAwait(false);
                    }

                    // Insert before another publication can evict borrowed packet resources.
                    // Keep charging for every placement even when it shares a single command.
                    int start = nextLabel;
                    DrawList2D recorded = RecordReadyLabels(canvas, labels.Labels, ref nextLabel, drawing, text, physicalScale, retained, budget, cancellationToken);
                    if (recorded.Count == 0)
                    {
                        continue;
                    }

                    int units = drawing is null ? recorded.Count : nextLabel - start;
                    retained = checked(retained + 512 + (units * 512L));
                    budget.Reserve(retained);

                    layer.Insert(order++, recorded, bounds);
                }
            }

            return (scene, labels.Labels.Count, retained);
        }
        catch
        {
            scene.Dispose();
            throw;
        }
    }

    internal long EstimateDrawingTileBytes(MapTileId id, MapTileViewportOptions options)
    {
        // The owner only inspects layer counts. Path segments and actual label placements
        // are accounted for on the worker before the corresponding commands are allocated.
        long estimate = TileSceneBytes + 128;
        long cap = Math.Min(options.MaxTileCommandBytes, Math.Max(estimate, options.MaxCommandBytes / 8));
        foreach (Entry entry in _entries)
        {
            if (entry.Id != id || entry.Retiring || entry.Lease is null || (_spatial && !IsCurrent(entry)))
            {
                continue;
            }

            foreach (MapStyleLayer paint in _style.Layers)
            {
                foreach (MapTileLayer layer in entry.Lease.Value.Layers)
                {
                    if (layer.Name == paint.SourceLayer)
                    {
                        int count = paint.Label is null ? layer.Features.Length : Math.Min(options.MaxLabelsPerTile, layer.Features.Length);
                        estimate += 768 + (1024L * count);
                        if (estimate >= cap)
                        {
                            return cap;
                        }
                    }
                }
            }

            break;
        }

        return Math.Min(estimate, cap);
    }

    private static DrawList2D RecordReadyLabels(
        Canvas2D canvas,
        List<ScenePlannedLabel> labels,
        ref int next,
        DrawList2D? drawing,
        TextDrawingContext2D text,
        float scale,
        long retained,
        TileCommandBudget budget,
        CancellationToken cancellationToken)
    {
        int pass = labels[next].Key.Pass;
        canvas.Begin();
        if (drawing is null)
        {
            long units = 0;
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                ScenePlannedLabel label = labels[next++];
                units += label.Layout.Drawings.Count + (label.Style.HaloWidth > 0 ? label.Layout.Geometry.Count : 0L);
                budget.Reserve(checked(retained + 512 + (units * 512)));
                canvas.Save();
                canvas.Translate(label.Origin);
                RecordSceneVectorLabel(canvas, label);
                canvas.Restore();
            }
            while (next < labels.Count && labels[next].Key.Pass == pass && labels[next].GetDrawingRun() is null);

            return canvas.End();
        }

        DrawingContentInstance2D[] batch = ArrayPool<DrawingContentInstance2D>.Shared.Rent(labels.Count - next);
        int count = 0;
        try
        {
            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                batch[count++] = new(drawing, Matrix3x2.CreateTranslation(labels[next++].Origin));
            }
            while (next < labels.Count && labels[next].Key.Pass == pass && labels[next].GetDrawingRun() is { } run
                && text.TryGetDrawing(run, out drawing, scale, labels[next].Style.Effect));

            budget.Reserve(checked(retained + 512 + (count * 512L)));
            canvas.DrawContentInstances(batch.AsSpan(0, count));
            return canvas.End();
        }
        finally
        {
            Array.Clear(batch, 0, count);
            ArrayPool<DrawingContentInstance2D>.Shared.Return(batch);
        }
    }

    private readonly record struct TileCommandBudget(long Limit, VirtualBuildContext? Context)
    {
        internal void Reserve(long bytes)
        {
            if (bytes > Limit)
            {
                throw new InvalidOperationException("Map tile drawing exceeds its per-tile preparation budget.");
            }

            Context?.EnsureReservation(bytes);
        }
    }
}
