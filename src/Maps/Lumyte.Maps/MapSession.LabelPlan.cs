using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Shares bounded label selection metadata between preflight and recording.</summary>
public sealed partial class MapSession
{
    private static void AddLabelCandidate(ref List<LabelFeatureCandidate>? features, ref long bytes, long budget, MapTileFeature feature, uint extent, TextLayout2D layout, MapLabelStyle style, double sourceSize)
    {
        if (features is null)
        {
            return;
        }

        bool lines = style.Placement is MapLabelPlacement.AlongLine or MapLabelPlacement.LineCenter;
        long charge = 64;
        if (lines)
        {
            foreach (MapTilePath path in feature.Paths)
            {
                charge = checked(charge + 128 + (path.Points.Length * 16L));
            }
        }

        if (charge > budget - bytes)
        {
            // A cost-only cache is still useful; large plans retain the exact direct path.
            features = null;
            bytes = 128;
            return;
        }

        SourceLabelLine[]? analyses = null;
        if (lines)
        {
            analyses = new SourceLabelLine[feature.Paths.Length];
            for (int i = 0; i < analyses.Length; i++)
            {
                analyses[i] = new(feature.Paths[i], sourceSize, extent);
            }
        }

        (double X, double Y)? area = style.Placement == MapLabelPlacement.PolygonInterior && InteriorAnchor(feature, out (double X, double Y) anchor) ? anchor : null;
        features.Add(new(feature, extent, layout, analyses, area));
        bytes += charge;
    }

    private static IEnumerable<LabelFeatureCandidate> LabelCandidates(MapTileContent source, MapStyleLayer paint, double zoom, CancellationToken cancellationToken = default)
    {
        foreach (MapTileLayer layer in source.Layers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (layer.Name != paint.SourceLayer)
            {
                continue;
            }

            foreach (MapTileFeature feature in layer.Features)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Eligible(feature, paint, zoom, false) && paint.Label!.TryGet(feature, out TextLayout2D? layout, out _))
                {
                    (double X, double Y)? area = paint.Label.Placement == MapLabelPlacement.PolygonInterior && InteriorAnchor(feature, out (double X, double Y) anchor) ? anchor : null;
                    yield return new(feature, layer.Extent, layout!, null, area);
                }
            }
        }
    }

    private IEnumerable<LabelFeatureCandidate> LabelCandidates(Entry entry, MapStyleLayer paint)
    {
        if (entry.RecordingCosts.TryGetValue(paint, out RecordingCost cost) && cost.Zoom == Camera.Zoom && cost.Features is { } prepared)
        {
            foreach (LabelFeatureCandidate feature in prepared)
            {
                yield return feature;
            }

            yield break;
        }

        foreach (LabelFeatureCandidate candidate in LabelCandidates(entry.Lease!.Value, paint, Camera.Zoom))
        {
            yield return candidate;
        }
    }

    private readonly record struct LabelFeatureCandidate(MapTileFeature Feature, uint Extent, TextLayout2D Layout, SourceLabelLine[]? Lines, (double X, double Y)? AreaAnchor);

    private sealed class SourceLabelLine
    {
        private readonly double[] _lengths;

        internal SourceLabelLine(MapTilePath path, double size, uint extent)
        {
            _lengths = new double[Math.Max(0, path.Points.Length - 1)];
            double raw = 0, scaled = 0;
            for (int index = 1; index < path.Points.Length; index++)
            {
                MapPoint a = path.Points[index - 1], b = path.Points[index];
                double dx = (double)b.X - a.X, dy = (double)b.Y - a.Y;
                double length = Math.Sqrt((dx * dx) + (dy * dy));
                _lengths[index - 1] = length;
                raw += length;
                scaled += length * size / extent;
            }

            RawLength = raw;
            ScaledLength = scaled;
            MiddleAngle = At(path, 0.5).Angle;
        }

        internal double RawLength { get; }

        internal double ScaledLength { get; }

        internal double MiddleAngle { get; }

        internal (double X, double Y, double Angle) At(MapTilePath path, double fraction)
        {
            // Keep the original subtraction order at repeat/segment boundaries.
            double remaining = RawLength * Math.Clamp(fraction, 0, 1);
            for (int index = 1; index < path.Points.Length; index++)
            {
                double length = _lengths[index - 1];
                if (length > 0 && (remaining <= length || index == path.Points.Length - 1))
                {
                    MapPoint a = path.Points[index - 1], b = path.Points[index];
                    double dx = (double)b.X - a.X, dy = (double)b.Y - a.Y;
                    double amount = Math.Clamp(remaining / length, 0, 1);
                    return (a.X + (dx * amount), a.Y + (dy * amount), Math.Atan2(dy, dx));
                }

                remaining -= length;
            }

            return default;
        }
    }
}
