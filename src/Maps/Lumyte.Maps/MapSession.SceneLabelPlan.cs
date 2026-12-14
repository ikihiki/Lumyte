using System.Buffers;
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Builds label placement snapshots without touching owner state or drawing resources.</summary>
public sealed partial class MapSession
{
    private static LabelCollisionIndex? _spareTileCollisions;

    private static SceneLabelPlan BuildSceneLabelPlan(List<SceneLabelInput> inputs, Vector2 viewport, double cameraX, double cameraY, int maxLabels, long budget, CancellationToken cancellationToken, bool containLabels = false, TileCommandBudget? tileBudget = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var labels = new List<ScenePlannedLabel>();
        double marginX = double.PositiveInfinity, marginY = double.PositiveInfinity;
        long bytes = 128;
        if (budget < bytes)
        {
            throw new InvalidOperationException("Label placement metadata exceeds the recording budget.");
        }

        if (inputs.Count == 0)
        {
            return new(labels, marginX, marginY, bytes);
        }

        // Reuse one tile-sized index, without sharing it across concurrent preparations.
        LabelCollisionIndex accepted = containLabels ? Interlocked.Exchange(ref _spareTileCollisions, null) ?? new() : new();
        try
        {
            MapDrawingScene2D.LabelPlanKey key = default;
            Action<int, TextLayout2D, MapLabelStyle, Vector2, GlyphPlacement[]?, DrawingOffset2D> emit = Emit;
            Action<LabelBox>? observe = containLabels ? null : Observe;
            foreach (SceneLabelInput input in inputs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IEnumerable<LabelFeatureCandidate> candidates = input.Candidates is { } prepared ? prepared : LabelCandidates(input.Source, input.Paint, input.Zoom, cancellationToken);
                for (int copy = 0; copy < input.Copies; copy++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    key = new(input.Pass, input.Source, input.Owner, input.Placement.First + copy);
                    PlaceLabels(candidates, input.SourceId, input.Owner, input.Paint, input.Placement, copy, cameraX, cameraY, viewport, maxLabels, accepted, emit, observe, cancellationToken, containLabels);
                }
            }

            return new(labels, marginX, marginY, bytes);

            void Emit(int ordinal, TextLayout2D layout, MapLabelStyle style, Vector2 origin, GlyphPlacement[]? curved, DrawingOffset2D worldOrigin)
            {
                long charge = checked(512L + ((curved?.LongLength ?? 0) * 96L));
                if (charge > budget - bytes)
                {
                    throw new InvalidOperationException("Label placement metadata exceeds the recording budget.");
                }

                tileBudget?.Reserve(TileSceneBytes + bytes + charge);
                labels.Add(new(new(key.Pass, key.Source, key.Owner, key.Copy, ordinal), layout, style, origin, curved, worldOrigin));
                bytes += charge;
            }

            void Observe(LabelBox ink)
            {
                marginX = Math.Min(marginX, Math.Min(Math.Abs(ink.Left - viewport.X), Math.Abs(ink.Right)));
                marginY = Math.Min(marginY, Math.Min(Math.Abs(ink.Top - viewport.Y), Math.Abs(ink.Bottom)));
            }
        }
        finally
        {
            if (containLabels)
            {
                accepted.Clear();
                Interlocked.CompareExchange(ref _spareTileCollisions, accepted, null);
            }
        }
    }

    private readonly record struct SceneLabelInput(int Pass, MapTileContent Source, MapTileId SourceId, MapTileId Owner, MapStyleLayer Paint, Placement Placement, int Copies, LabelFeatureCandidate[]? Candidates, double Zoom);

    private sealed record ScenePlannedLabel(MapDrawingScene2D.LabelKey Key, TextLayout2D Layout, MapLabelStyle Style, Vector2 Origin, GlyphPlacement[]? Curved, DrawingOffset2D WorldOrigin)
    {
        private GlyphRun2D? _placedRun;

        internal GlyphRun2D? GetDrawingRun()
        {
            GlyphRun2D? shared = Layout.GlyphRun;
            GlyphPlacement[]? curved = Curved;
            if (shared is null || curved is null)
            {
                return shared;
            }

            if (_placedRun is not null)
            {
                return _placedRun;
            }

            // GlyphRun2D takes its own immutable snapshot before the scratch storage is returned.
            GlyphPlacement2D[] glyphs = ArrayPool<GlyphPlacement2D>.Shared.Rent(curved.Length);
            try
            {
                for (int index = 0; index < curved.Length; index++)
                {
                    GlyphPlacement2D glyph = shared.Glyphs[index];
                    glyphs[index] = glyph with { Transform = glyph.Transform * curved[index].Transform };
                }

                return _placedRun = new(new ArraySegment<GlyphPlacement2D>(glyphs, 0, curved.Length), shared.Paint);
            }
            finally
            {
                ArrayPool<GlyphPlacement2D>.Shared.Return(glyphs, clearArray: true);
            }
        }
    }

    private sealed record SceneLabelPlan(List<ScenePlannedLabel> Labels, double MarginX, double MarginY, long Bytes);
}
