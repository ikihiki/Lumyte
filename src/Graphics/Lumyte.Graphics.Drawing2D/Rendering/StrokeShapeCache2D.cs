using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

// Bounded lookup borrowing the preceding frame's geometry. Clear after preparation.
internal sealed class StrokeShapeCache2D(long budget = 128 * 1024 * 1024)
{
    private readonly Dictionary<Key, Shape> _entries = [];

    internal long Bytes { get; private set; }

    internal long PeakBytes { get; private set; }

    internal int Hits { get; private set; }

    internal int Builds { get; private set; }

    internal int RegionBuilds { get; private set; }

    internal void BeginFrame()
    {
        Hits = Builds = RegionBuilds = 0;
        PeakBytes = 0;
    }

    internal bool Contains(Path2D path, StrokeStyle2D style, Matrix3x2 linear, bool analytic, bool partition)
    {
        linear.Translation = Vector2.Zero;
        return _entries.ContainsKey(new(path, style, linear, analytic, partition));
    }

    internal Shape Get(Path2D path, StrokeStyle2D style, Matrix3x2 linear, bool analytic, bool partition, PrecomputedDrawingContent2D? precomputation)
    {
        linear.Translation = Vector2.Zero;
        var key = new Key(path, style, linear, analytic, partition);
        if (_entries.TryGetValue(key, out Shape? found))
        {
            Hits++;
            return found;
        }

        Vector4[] data = StrokeGeometry2D.Build(path, style, linear, analytic, precomputation);
        StrokeRegionIndex2D.Region[] regions = partition ? StrokeRegionIndex2D.Build(data, linear, analytic) : [];
        Builds++;
        RegionBuilds += partition ? 1 : 0;
        return new(key, data, regions, 0);
    }

    internal void Remember(Path2D path, StrokeStyle2D style, Matrix3x2 linear, bool analytic, bool partition, Vector4[] data, StrokeRegionIndex2D.Region[] regions)
    {
        linear.Translation = Vector2.Zero;
        var key = new Key(path, style, linear, analytic, partition);
        if (_entries.ContainsKey(key))
        {
            return;
        }

        long bytes = 512L + (path.Segments.Count * 32L) + (data.Length * 16L);
        foreach (StrokeRegionIndex2D.Region region in regions)
        {
            bytes += 64L + (region.Primitives.Length * 4L);
        }

        if (Bytes + bytes <= budget)
        {
            _entries.Add(key, new(key, data, regions, bytes));
            Bytes += bytes;
            PeakBytes = Math.Max(PeakBytes, Bytes);
        }
    }

    internal void Clear()
    {
        _entries.Clear();
        Bytes = 0;
    }

    internal readonly record struct Key(Path2D Path, StrokeStyle2D Style, Matrix3x2 Linear, bool Analytic, bool Partition);

    internal sealed record Shape(Key Identity, Vector4[] Data, StrokeRegionIndex2D.Region[] Regions, long Bytes);
}
