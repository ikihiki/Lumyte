using System.Buffers;
using System.Numerics;
using Microsoft.Extensions.ObjectPool;

namespace Lumyte.Graphics.Drawing2D;

// Experimental CPU preparation. Curves retain their control points for GPU
// evaluation; the other paths use the same 1/512 physical-pixel flattening.
internal static class FillExperimentGeometry2D
{
    private static readonly ObjectPool<List<Vector4>> _edgeLists = new DefaultObjectPool<List<Vector4>>(new EdgeListPolicy(), 4);

    internal static Vector4[] Edges(Path2D path, Matrix3x2 transform, float precision = 64)
    {
        List<Vector4> result = _edgeLists.Get();
        try
        {
            PathFlattening2D.AppendFillEdges(path, transform * Matrix3x2.CreateScale(precision), 1, transform, result);
            return result.ToArray();
        }
        finally
        {
            _edgeLists.Return(result);
        }
    }

    internal static void AppendDenseRowMasks(
        List<Vector4> output,
        List<Vector4> edges,
        ReadOnlySpan<uint> candidates,
        Vector2 shift,
        Vector4 bounds,
        Vector4 clip,
        int row,
        FillRule2D rule)
    {
        const int ChunkSize = 2048;
        int width = (int)bounds.Z, sampleCount = width * 4, origin = (int)bounds.X * 4;
        int first = (int)Math.Clamp(MathF.Ceiling((clip.X * 4) - 0.5f) - origin, 0, sampleCount);
        int end = (int)Math.Clamp(MathF.Ceiling((clip.Z * 4) - 0.5f) - origin, first, sampleCount);
        int[] rented = ArrayPool<int>.Shared.Rent(sampleCount + width);
        try
        {
            Span<int> changes = rented.AsSpan(0, sampleCount);
            Span<int> masks = rented.AsSpan(sampleCount, width);
            masks.Clear();
            Vector4 edgeShift = new(shift.X, shift.Y, shift.X, shift.Y);
            for (int sample = 0; sample < 4; sample++)
            {
                float y = row + ((sample + 0.5f) / 4);
                if (y < clip.Y || y >= clip.W)
                {
                    continue;
                }

                changes.Clear();
                for (int offset = 0; offset < candidates.Length; offset += ChunkSize)
                {
                    foreach (uint index in candidates.Slice(offset, Math.Min(ChunkSize, candidates.Length - offset)))
                    {
                        Vector4 edge = edges[(int)index] + edgeShift;
                        int direction = edge.Y <= y && y < edge.W ? 1 : edge.W <= y && y < edge.Y ? -1 : 0;
                        if (direction != 0)
                        {
                            float crossing = edge.X + (((y - edge.Y) * (edge.Z - edge.X)) / (edge.W - edge.Y));
                            int start = (int)Math.Clamp(MathF.Ceiling((crossing * 4) - 0.5f) - origin, first, end);
                            if (start < end)
                            {
                                changes[start] += direction;
                            }
                        }
                    }
                }

                // Decide inside/outside after summing every chunk's signed crossings.
                // All crossings left of the clip still contribute to its starting winding.
                int winding = 0;
                for (int x = first; x < end; x++)
                {
                    winding += changes[x];
                    bool inside = rule == FillRule2D.EvenOdd ? (winding & 1) != 0 : winding != 0;
                    if (inside)
                    {
                        masks[x / 4] |= 1 << ((sample * 4) + (x & 3));
                    }
                }
            }

            for (int x = 0; x < width; x += 4)
            {
                output.Add(new(
                    BitConverter.Int32BitsToSingle(masks[x]),
                    x + 1 < width ? BitConverter.Int32BitsToSingle(masks[x + 1]) : 0,
                    x + 2 < width ? BitConverter.Int32BitsToSingle(masks[x + 2]) : 0,
                    x + 3 < width ? BitConverter.Int32BitsToSingle(masks[x + 3]) : 0));
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rented);
        }
    }

    internal static Vector4[] Curves(Path2D path, Matrix3x2 transform)
    {
        var result = new List<Vector4>();
        Vector2 current = default, start = default;
        bool open = false;
        foreach (PathSegment2D segment in path.Segments)
        {
            if (segment.Verb == PathVerb2D.Move)
            {
                Close();
                current = start = Vector2.Transform(segment.P0, transform);
                open = true;
                continue;
            }

            if (segment.Verb == PathVerb2D.Close)
            {
                Close();
                continue;
            }

            Vector2 p0 = Vector2.Transform(segment.P0, transform), p1 = Vector2.Transform(segment.P1, transform), p2 = Vector2.Transform(segment.P2, transform);
            Vector2[] control = segment.Verb switch
            {
                PathVerb2D.Line => [current, p0],
                PathVerb2D.Quadratic => [current, p0, p1],
                PathVerb2D.Cubic => [current, p0, p1, p2],
                _ => throw new NotSupportedException(),
            };
            AddMonotone(control, result);
            current = control[^1];
            open = true;
        }

        Close();
        return result.ToArray();

        void Close()
        {
            if (open && current != start)
            {
                AddMonotone([current, start], result);
            }

            current = start;
            open = false;
        }
    }

    internal static Vector4[] PackEdges(Vector4[] edges)
    {
        var data = new Vector4[edges.Length * 3];
        for (int index = 0; index < edges.Length; index++)
        {
            Vector4 edge = edges[index];
            data[index * 3] = edge;
            data[(index * 3) + 2] = new(1, Math.Min(edge.Y, edge.W), Math.Max(edge.Y, edge.W), Math.Max(edge.X, edge.Z));
        }

        return data;
    }

    internal static Vector4[] Scanline(Vector4[] edges, FillRule2D rule, int width, int height, Vector4 clip, Vector4 color)
    {
        var output = new List<Vector4>();
        var crossings = new List<(double X, int Direction)>();
        int[] coverage = new int[width];
        int left = Math.Max(0, (int)MathF.Floor(clip.X)), right = Math.Min(width, (int)MathF.Ceiling(clip.Z));
        for (int y = Math.Max(0, (int)MathF.Floor(clip.Y)); y < Math.Min(height, (int)MathF.Ceiling(clip.W)); y++)
        {
            Array.Clear(coverage);
            for (int sy = 0; sy < 4; sy++)
            {
                double sampleY = y + ((sy + 0.5) / 4);
                if (sampleY < clip.Y || sampleY >= clip.W)
                {
                    continue;
                }

                crossings.Clear();
                foreach (Vector4 edge in edges)
                {
                    if ((edge.Y <= sampleY && edge.W > sampleY) || (edge.W <= sampleY && edge.Y > sampleY))
                    {
                        double x = edge.X + ((sampleY - edge.Y) * (edge.Z - edge.X) / (edge.W - edge.Y));
                        crossings.Add((x, edge.W > edge.Y ? 1 : -1));
                    }
                }

                crossings.Sort((left, right) => left.X.CompareTo(right.X));
                int winding = 0;
                for (int index = 0; index + 1 < crossings.Count; index++)
                {
                    winding += crossings[index].Direction;
                    if (rule == FillRule2D.EvenOdd ? (winding & 1) == 0 : winding == 0)
                    {
                        continue;
                    }

                    double low = Math.Max(0, Math.Max(clip.X, crossings[index].X));
                    double high = Math.Min(width, Math.Min(clip.Z, crossings[index + 1].X));
                    if (high <= low)
                    {
                        continue;
                    }

                    int first = (int)Math.Ceiling((low * 4) - 0.5), end = (int)Math.Ceiling((high * 4) - 0.5);
                    for (int x = first / 4; x <= (end - 1) / 4 && x < width; x++)
                    {
                        if (end > first)
                        {
                            coverage[x] += Math.Max(0, Math.Min(end, (x + 1) * 4) - Math.Max(first, x * 4));
                        }
                    }
                }
            }

            for (int x = left; x < right;)
            {
                int end = x + 1, hits = coverage[x];
                while (end < right && coverage[end] == hits)
                {
                    end++;
                }

                if (hits != 0)
                {
                    output.Add(new(x, y, end - x, 1));
                    output.Add(color * (hits / 16f));
                }

                x = end;
            }
        }

        return output.ToArray();
    }

    private static void AddMonotone(Vector2[] control, List<Vector4> output)
    {
        var roots = new List<double>();
        if (control.Length == 3)
        {
            double denominator = control[0].Y - (2.0 * control[1].Y) + control[2].Y;
            if (denominator != 0)
            {
                roots.Add((control[0].Y - control[1].Y) / denominator);
            }
        }
        else if (control.Length == 4)
        {
            double a = -control[0].Y + (3.0 * control[1].Y) - (3.0 * control[2].Y) + control[3].Y;
            double b = 2.0 * (control[0].Y - (2.0 * control[1].Y) + control[2].Y);
            double c = control[1].Y - control[0].Y;
            if (Math.Abs(a) < 1e-12)
            {
                if (b != 0)
                {
                    roots.Add(-c / b);
                }
            }
            else if ((b * b) - (4 * a * c) >= 0)
            {
                double d = Math.Sqrt((b * b) - (4 * a * c));
                roots.Add((-b - d) / (2 * a));
                roots.Add((-b + d) / (2 * a));
            }
        }

        double previous = 0;
        foreach (double root in roots.Where(value => value > 0 && value < 1).Distinct().Order())
        {
            (Vector2[] left, Vector2[] right) = Split(control, (float)((root - previous) / (1 - previous)));
            Pack(left);
            control = right;
            previous = root;
        }

        Pack(control);

        void Pack(Vector2[] points)
        {
            if (points[0].Y == points[^1].Y)
            {
                return;
            }

            Vector2 a = points[0], b = points[1], c = points.Length > 2 ? points[2] : default, d = points.Length > 3 ? points[3] : default;
            output.Add(new(a, b.X, b.Y));
            output.Add(new(c, d.X, d.Y));
            output.Add(new(points.Length - 1, Math.Min(a.Y, points[^1].Y), Math.Max(a.Y, points[^1].Y), points.Max(point => point.X)));
        }
    }

    private static (Vector2[] Left, Vector2[] Right) Split(Vector2[] points, float t)
    {
        Vector2[] work = (Vector2[])points.Clone(), left = new Vector2[points.Length], right = new Vector2[points.Length];
        left[0] = work[0];
        right[^1] = work[^1];
        for (int level = 1; level < points.Length; level++)
        {
            for (int index = 0; index < points.Length - level; index++)
            {
                work[index] = Vector2.Lerp(work[index], work[index + 1], t);
            }

            left[level] = work[0];
            right[points.Length - 1 - level] = work[points.Length - 1 - level];
        }

        return (left, right);
    }

    private sealed class EdgeListPolicy : PooledObjectPolicy<List<Vector4>>
    {
        public override List<Vector4> Create() => [];

        public override bool Return(List<Vector4> obj)
        {
            obj.Clear();
            return obj.Capacity <= PathFlattening2D.MaximumEdges;
        }
    }
}
