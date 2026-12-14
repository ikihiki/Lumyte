using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

// Geometry only: no render targets or cached pixels. Paths use Y strips because
// winding depends on edges to either side of a sample; triangles use XY cells.
internal static class GeometryIndex2D
{
    internal const uint Indexed = 0x80000000;
    internal const uint CellIndexed = 0x40000000;

    internal static bool TryBuild(List<Vector4> data, int first, int count, bool mesh, out int cells)
    {
        cells = 0;
        if (count < 32 || (AppContext.TryGetSwitch("Lumyte.Drawing2D.DisableGeometryIndex", out bool disabled) && disabled))
        {
            return false;
        }

        int stride = mesh ? 3 : 1;
        Vector2 minimum = new(float.PositiveInfinity), maximum = new(float.NegativeInfinity);
        var bounds = new (Vector2 Min, Vector2 Max)[count];
        for (int i = 0; i < count; i++)
        {
            Vector4 a = data[first + (i * stride)];
            Vector2 lo = new(a.X, a.Y), hi = lo;
            if (mesh)
            {
                Vector4 b = data[first + (i * 3) + 1], c = data[first + (i * 3) + 2];
                lo = Vector2.Min(lo, Vector2.Min(new(b.X, b.Y), new(c.X, c.Y)));
                hi = Vector2.Max(hi, Vector2.Max(new(b.X, b.Y), new(c.X, c.Y)));
            }
            else
            {
                lo = Vector2.Min(lo, new(a.Z, a.W));
                hi = Vector2.Max(hi, new(a.Z, a.W));
            }

            bounds[i] = (lo, hi);
            minimum = Vector2.Min(minimum, lo);
            maximum = Vector2.Max(maximum, hi);
        }

        Vector2 extent = maximum - minimum;
        if (!float.IsFinite(extent.X) || !float.IsFinite(extent.Y) || extent.X <= 0 || extent.Y <= 0)
        {
            return false;
        }

        int columns = mesh ? Math.Clamp((int)Math.Sqrt(count / 2d), 2, 128) : 1;
        int rows = mesh ? columns : Math.Clamp(count / 4, 2, 128);
        var buckets = new List<uint>?[columns * rows];
        long references = 0;
        for (int i = 0; i < count; i++)
        {
            (Vector2 lo, Vector2 hi) = bounds[i];

            // Include both sides of every cell boundary, including roundoff in
            // CPU/shader bin arithmetic. Final coverage still uses original data.
            int x0 = mesh ? Bin(lo.X, minimum.X, extent.X, columns) - 1 : 0;
            int x1 = mesh ? Bin(hi.X, minimum.X, extent.X, columns) + 1 : 0;
            int y0 = Bin(lo.Y, minimum.Y, extent.Y, rows) - 1;
            int y1 = Bin(hi.Y, minimum.Y, extent.Y, rows) + 1;
            for (int y = Math.Max(0, y0); y <= Math.Min(rows - 1, y1); y++)
            {
                for (int x = Math.Max(0, x0); x <= Math.Min(columns - 1, x1); x++)
                {
                    (buckets[(y * columns) + x] ??= []).Add((uint)i);
                    if (++references > (long)count * 16)
                    {
                        return false; // Long overlapping primitives: keep the bounded linear route.
                    }
                }
            }
        }

        int packed = buckets.Sum(bucket => ((bucket?.Count ?? 0) + 3) / 4);
        int original = checked(count * stride);
        int total = checked(2 + buckets.Length + original + packed);

        // Charge both the copied geometry and index to the existing hard budget.
        if (total >= original * 4 || data.Count - original + total > 262144)
        {
            return false;
        }

        Vector4[] geometry = data.GetRange(first, original).ToArray();
        data.RemoveRange(first, original);
        data.Add(new(minimum, extent.X, extent.Y));
        data.Add(Bits((uint)columns, (uint)rows, (uint)(2 + buckets.Length), (uint)count));
        int directory = data.Count;
        data.AddRange(new Vector4[buckets.Length]);
        data.AddRange(geometry);
        for (int i = 0; i < buckets.Length; i++)
        {
            List<uint>? bucket = buckets[i];
            data[directory + i] = Bits((uint)(data.Count - first), (uint)(bucket?.Count ?? 0), 0, 0);
            if (bucket is null)
            {
                continue;
            }

            for (int j = 0; j < bucket.Count; j += 4)
            {
                data.Add(Bits(bucket[j], j + 1 < bucket.Count ? bucket[j + 1] : 0, j + 2 < bucket.Count ? bucket[j + 2] : 0, j + 3 < bucket.Count ? bucket[j + 3] : 0));
            }
        }

        cells = total;
        return true;
    }

    private static int Bin(float value, float origin, float extent, int count) => Math.Clamp((int)(((double)value - origin) / extent * count), 0, count - 1);

    private static Vector4 Bits(uint x, uint y, uint z, uint w) => new(BitConverter.UInt32BitsToSingle(x), BitConverter.UInt32BitsToSingle(y), BitConverter.UInt32BitsToSingle(z), BitConverter.UInt32BitsToSingle(w));
}
