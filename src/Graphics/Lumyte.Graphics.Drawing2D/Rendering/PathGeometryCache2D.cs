using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

// Renderer-owned CPU geometry only. Translation and paint never affect local stroke geometry.
internal sealed class PathGeometryCache2D(long budget = 8 * 1024 * 1024)
{
    private readonly object _gate = new();
    private readonly Dictionary<Key, LinkedListNode<Entry>> _entries = [];
    private readonly LinkedList<Entry> _lru = [];
    private long _bytes;

    internal long Bytes
    {
        get
        {
            lock (_gate)
            {
                return _bytes;
            }
        }
    }

    internal Vector4[] Stroke(Path2D path, StrokeStyle2D style, Matrix3x2 transform, bool analytic, PrecomputedDrawingContent2D? precomputation = null)
    {
        transform.Translation = Vector2.Zero;
        if ((path.OptimizationHints & PathOptimizationHints2D.ReuseGeometry) == 0 && precomputation is null)
        {
            return StrokeGeometry2D.Build(path, style, transform, analytic, precomputation);
        }

        var key = new Key(path, style, transform, analytic, precomputation?.Find(path, transform)?.Scale ?? 0);
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out LinkedListNode<Entry>? node))
            {
                _lru.Remove(node);
                _lru.AddLast(node);
                return node.Value.Data;
            }

            Vector4[] data = StrokeGeometry2D.Build(path, style, transform, analytic, precomputation);
            long bytes = checked(((long)data.Length * 16) + ((long)path.Segments.Count * 32) + 256);
            if (bytes > budget)
            {
                return data;
            }

            while (_bytes + bytes > budget && _lru.First is { } first)
            {
                _entries.Remove(first.Value.Key);
                _bytes -= first.Value.Bytes;
                _lru.RemoveFirst();
            }

            _entries.Add(key, _lru.AddLast(new Entry(key, data, bytes)));
            _bytes += bytes;
            return data;
        }
    }

    internal void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            _lru.Clear();
            _bytes = 0;
        }
    }

    private sealed record Key(Path2D Path, StrokeStyle2D Style, Matrix3x2 LinearTransform, bool Analytic, float AnalysisScale);

    private sealed record Entry(Key Key, Vector4[] Data, long Bytes);
}
