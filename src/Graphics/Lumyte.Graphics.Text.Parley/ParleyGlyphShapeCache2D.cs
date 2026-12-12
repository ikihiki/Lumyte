using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text.Parley;

// Content identity includes all local outline coordinates, hence font variations and
// outline generation changes. Native font IDs never escape into a shared cache key.
internal static class ParleyGlyphShapeCache2D
{
    private static readonly Dictionary<int, List<WeakReference<GlyphShape2D>>> _shapes = [];
    private static readonly object _gate = new();

    internal static GlyphShape2D Share(Path2D outline)
    {
        HashCode hash = default;
        foreach (PathSegment2D segment in outline.Segments)
        {
            hash.Add(segment);
        }

        int key = hash.ToHashCode();
        lock (_gate)
        {
            if (!_shapes.TryGetValue(key, out List<WeakReference<GlyphShape2D>>? bucket))
            {
                if (_shapes.Count >= 8192)
                {
                    _shapes.Clear();
                }

                _shapes[key] = bucket = [];
            }

            foreach (WeakReference<GlyphShape2D> weak in bucket.ToArray())
            {
                if (!weak.TryGetTarget(out GlyphShape2D? shape))
                {
                    bucket.Remove(weak);
                }
                else if (shape.Outline.Segments.SequenceEqual(outline.Segments))
                {
                    return shape;
                }
            }

            var created = new GlyphShape2D(outline);
            bucket.Add(new(created));
            return created;
        }
    }
}
