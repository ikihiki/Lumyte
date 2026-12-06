using System.Collections.Immutable;

namespace Lumyte.Maps.Mvt;

/// <summary>Bounded CPU tile clipping of explicit inline line sources, preserving original source fractions.</summary>
public static class GeoJsonLineTilePreparation
{
    /// <summary>Prepares one XYZ tile from an inline world-line FeatureCollection; no workers, I/O or registration.</summary>
    /// <param name="input">Stable UTF8 GeoJSON during this call; output retains no input bytes.</param>
    /// <param name="tile">XYZ target, wrapped X, zoom0..16; projected quantization remains explicit.</param>
    /// <param name="profile">Shared cumulative source preparation and clipping allocation capacities.</param>
    /// <param name="layerName">Application layer name.</param>
    /// <param name="sourceRevision">Original source revision, unchanged by clipping.</param>
    /// <param name="buffer">Nonnegative tile-coordinate buffer, at most one tile extent and within signed coordinate capacity; output extent stays unbuffered.</param>
    /// <param name="cancellationToken">Checked before preparation and throughout clipping.</param>
    /// <returns>Detached immutable tile; invisible features omitted, original IDs/attributes/total lengths retained.</returns>
    public static MapTileContent Parse(ReadOnlyMemory<byte> input, MapTileId tile, MapTileLoadProfile profile, string layerName, string sourceRevision = "", int buffer = 0, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        cancellationToken.ThrowIfCancellationRequested();
        tile = tile.Normalize();
        if (tile.Zoom > 16)
        {
            throw new ArgumentOutOfRangeException(nameof(tile));
        }

        uint extent = GeoJsonLinePreparation.WorldExtent >> tile.Zoom;
        if (buffer < 0 || buffer > Math.Min(extent, int.MaxValue - (long)extent))
        {
            throw new ArgumentOutOfRangeException(nameof(buffer));
        }

        MapTileContent world = GeoJsonLinePreparation.Parse(input, profile, layerName, sourceRevision, cancellationToken);
        var budget = new DecodeBudget(profile, input.Length);

        // Source staging and output clipping share one cumulative reservation, not two independent allowances.
        budget.Charge(world.PeakBuildBytes - input.Length, false);
        MapTileLayer layer = world.Layers[0];
        double left = (double)tile.X * extent;
        double top = (double)tile.Y * extent;
        budget.Charge(256 + (16L * layer.Features.Length), false);
        var features = new List<MapTileFeature>(layer.Features.Length);
        foreach (MapTileFeature feature in layer.Features)
        {
            cancellationToken.ThrowIfCancellationRequested();
            long vertices = feature.Paths.Sum(path => (long)path.Points.Length);
            budget.Charge(256 + (32 * vertices), false);
            var paths = new List<MapTilePath>();
            foreach (MapTilePath path in feature.Paths)
            {
                Clip(path, extent, left, top, buffer, paths, budget, cancellationToken);
            }

            if (paths.Count > 0)
            {
                budget.Features(1);
                budget.Charge(128 + (8L * paths.Count));
                features.Add(feature with { Paths = paths.ToImmutableArray() });
            }
        }

        budget.Charge(128 + (8L * features.Count));
        cancellationToken.ThrowIfCancellationRequested();

        // Conservatively retain the original decoded charge for shared immutable attributes/metadata.
        return new([new(layer.Name, extent, features.ToImmutableArray())], world.SourceRevision, checked(world.RetainedBytes + budget.Retained), checked(input.Length + budget.Total));
    }

    private static void Clip(MapTilePath source, uint extent, double left, double top, int buffer, List<MapTilePath> output, DecodeBudget budget, CancellationToken stop)
    {
        MapLineMetrics metrics = source.LineMetrics ?? throw new InvalidDataException("Original line metrics are required.");
        budget.Charge(1024 + (128L * source.Points.Length), false);
        var points = new List<MapPoint>(source.Points.Length);
        var fractions = new List<double>(source.Points.Length);
        for (int i = 1; i < source.Points.Length; i++)
        {
            stop.ThrowIfCancellationRequested();
            MapPoint a = source.Points[i - 1];
            MapPoint b = source.Points[i];
            double dx = (double)b.X - a.X;
            double dy = (double)b.Y - a.Y;
            double enter = 0, exit = 1;
            if (!Edge(-dx, a.X - left + buffer, ref enter, ref exit) || !Edge(dx, left + extent + buffer - a.X, ref enter, ref exit)
                || !Edge(-dy, a.Y - top + buffer, ref enter, ref exit) || !Edge(dy, top + extent + buffer - a.Y, ref enter, ref exit) || enter >= exit)
            {
                Flush();
                continue;
            }

            MapPoint first = Point(enter);
            MapPoint last = Point(exit);
            double start = Fraction(enter);
            double end = Fraction(exit);
            if (first == last || start >= end)
            {
                throw new InvalidDataException("Clipped line collapses at the source quantization precision.");
            }

            if (points.Count > 0 && (points[^1] != first || fractions[^1] != start))
            {
                Flush();
            }

            if (points.Count == 0)
            {
                points.Add(first);
                fractions.Add(start);
            }

            points.Add(last);
            fractions.Add(end);
            if (exit < 1)
            {
                Flush();
            }

            MapPoint Point(double t) => new((int)Math.Clamp(Math.Round(a.X + (dx * t) - left), -buffer, (double)extent + buffer), (int)Math.Clamp(Math.Round(a.Y + (dy * t) - top), -buffer, (double)extent + buffer));
            double Fraction(double t) => t == 0 ? metrics.Progress[i - 1] : t == 1 ? metrics.Progress[i]
                : metrics.Progress[i - 1] + ((metrics.Progress[i] - metrics.Progress[i - 1]) * t);
        }

        Flush();

        void Flush()
        {
            if (points.Count == 0)
            {
                return;
            }

            budget.Vertices(points.Count);
            budget.Charge(256 + (32L * points.Count));
            output.Add(new(points.ToImmutableArray(), false) { LineMetrics = new(fractions.ToArray(), metrics.TotalProjectedLength) });
            points.Clear();
            fractions.Clear();
        }
    }

    private static bool Edge(double p, double q, ref double enter, ref double exit)
    {
        if (p == 0)
        {
            return q >= 0;
        }

        double t = q / p;
        if (p < 0)
        {
            enter = Math.Max(enter, t);
        }
        else
        {
            exit = Math.Min(exit, t);
        }

        return enter <= exit;
    }
}
