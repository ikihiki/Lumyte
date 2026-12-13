using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Builds label placement snapshots without touching owner state or drawing resources.</summary>
public sealed partial class MapSession
{
    private static SceneLabelPlan BuildSceneLabelPlan(IEnumerable<SceneLabelInput> inputs, Vector2 viewport, double cameraX, double cameraY, int maxLabels, long budget, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var labels = new List<ScenePlannedLabel>();
        var accepted = new LabelCollisionIndex();
        double marginX = double.PositiveInfinity, marginY = double.PositiveInfinity;
        long bytes = 128;
        if (budget < bytes)
        {
            throw new InvalidOperationException("Label placement metadata exceeds the recording budget.");
        }

        foreach (SceneLabelInput input in inputs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IEnumerable<LabelFeatureCandidate> candidates = input.Candidates is { } prepared ? prepared : LabelCandidates(input.Source, input.Paint, input.Zoom, cancellationToken);
            for (int copy = 0; copy < input.Copies; copy++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int repetition = copy;
                PlaceLabels(
                    candidates,
                    input.SourceId,
                    input.Owner,
                    input.Paint,
                    input.Placement,
                    copy,
                    cameraX,
                    cameraY,
                    viewport,
                    maxLabels,
                    accepted,
                    (ordinal, layout, style, origin, curved, worldOrigin) =>
                    {
                        long charge = checked(512L + ((curved?.LongLength ?? 0) * 96L));
                        if (charge > budget - bytes)
                        {
                            throw new InvalidOperationException("Label placement metadata exceeds the recording budget.");
                        }

                        var key = new MapDrawingScene2D.LabelKey(input.Pass, input.Source, input.Owner, input.Placement.First + repetition, ordinal);
                        labels.Add(new(key, layout, style, origin, curved, worldOrigin));
                        bytes += charge;
                    },
                    ink =>
                    {
                        marginX = Math.Min(marginX, Math.Min(Math.Abs(ink.Left - viewport.X), Math.Abs(ink.Right)));
                        marginY = Math.Min(marginY, Math.Min(Math.Abs(ink.Top - viewport.Y), Math.Abs(ink.Bottom)));
                    },
                    cancellationToken);
            }
        }

        return new(labels.ToArray(), marginX, marginY, bytes);
    }

    private sealed record SceneLabelInput(int Pass, MapTileContent Source, MapTileId SourceId, MapTileId Owner, MapStyleLayer Paint, Placement Placement, int Copies, LabelFeatureCandidate[]? Candidates, double Zoom);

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

            return _placedRun ??= new(shared.Glyphs.Select((glyph, index) => glyph with { Transform = glyph.Transform * curved[index].Transform }).ToArray(), shared.Paint);
        }
    }

    private sealed record SceneLabelPlan(ScenePlannedLabel[] Labels, double MarginX, double MarginY, long Bytes);
}
