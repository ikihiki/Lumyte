using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text.Parley.Interop;

namespace Lumyte.Graphics.Text.Parley;

// A native font ID is local to an engine. Compare actual outline geometry before
// sharing across engines, sizes or variations. Never retain the native span.
internal static class ParleyGlyphShapeCache2D
{
    private static readonly ConcurrentDictionary<int, WeakReference<GlyphShape2D>> _shapes = new(concurrencyLevel: 1, capacity: 256);
    private static readonly object _gate = new();

    internal static GlyphShape2D Share(ReadOnlySpan<LpPathSegment> outline, PathBuilder2D builder)
    {
        HashCode hash = default;
        hash.AddBytes(MemoryMarshal.AsBytes(outline));
        int key = hash.ToHashCode();
        if (_shapes.TryGetValue(key, out WeakReference<GlyphShape2D>? cached)
            && cached.TryGetTarget(out GlyphShape2D? shape) && Matches(outline, shape.Outline.Segments))
        {
            return shape;
        }

        var created = new GlyphShape2D(ParleyLayoutImporter2D.BuildPath(outline, Matrix3x2.Identity, builder));
        lock (_gate)
        {
            // Another importer may have filled this slot while we built the path.
            if (_shapes.TryGetValue(key, out WeakReference<GlyphShape2D>? current) && current != cached
                && current.TryGetTarget(out shape) && Matches(outline, shape.Outline.Segments))
            {
                return shape;
            }

            if (_shapes.Count >= 8192)
            {
                _shapes.Clear();
            }

            _shapes[key] = new(created);
        }

        return created;
    }

    private static bool Matches(ReadOnlySpan<LpPathSegment> outline, IReadOnlyList<PathSegment2D> segments)
    {
        if (outline.Length != segments.Count)
        {
            return false;
        }

        for (int i = 0; i < outline.Length; i++)
        {
            ref readonly LpPathSegment native = ref outline[i];
            PathSegment2D segment = segments[i];
            if (native.kind != (uint)segment.Verb
                || (native.kind < 4 && segment.P0 != new Vector2(native.x0, native.y0))
                || (native.kind is 2 or 3 && segment.P1 != new Vector2(native.x1, native.y1))
                || (native.kind == 3 && segment.P2 != new Vector2(native.x2, native.y2)))
            {
                return false;
            }
        }

        return true;
    }
}
