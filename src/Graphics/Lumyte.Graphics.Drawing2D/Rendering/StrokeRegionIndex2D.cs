using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

// Translation-independent geometry bins; integer region boundaries never overlap.
internal static class StrokeRegionIndex2D
{
    internal static Region[] Build(Vector4[] data, Matrix3x2 linear, bool analytic)
    {
        if (data.Length == 0)
        {
            return [];
        }

        var boxes = new (Vector2 Min, Vector2 Max)[data.Length / 3];
        Vector2 minimum = new(float.PositiveInfinity), maximum = new(float.NegativeInfinity);
        for (int index = 0; index < boxes.Length; index++)
        {
            Vector4 a = data[index * 3], b = data[(index * 3) + 1], c = data[(index * 3) + 2];
            Vector2 lo, hi;
            if (analytic && (uint)c.W != 2)
            {
                var center = Vector2.Transform(new(a.X, a.Y), linear);
                var extent = new Vector2(MathF.Sqrt((linear.M11 * linear.M11) + (linear.M21 * linear.M21)) * b.X, MathF.Sqrt((linear.M12 * linear.M12) + (linear.M22 * linear.M22)) * b.X);
                Vector2 end = (uint)c.W == 1 ? Vector2.Transform(new(a.Z, a.W), linear) : center;
                lo = Vector2.Min(center, end) - extent;
                hi = Vector2.Max(center, end) + extent;
            }
            else
            {
                Vector2 pa = Vector2.Transform(new(a.X, a.Y), linear), pb = Vector2.Transform(new(b.X, b.Y), linear), pc = Vector2.Transform(new(c.X, c.Y), linear);
                lo = Vector2.Min(pa, Vector2.Min(pb, pc));
                hi = Vector2.Max(pa, Vector2.Max(pb, pc));
            }

            // Fractional translation lies in [0,1); retain a conservative margin.
            boxes[index] = (lo - Vector2.One, hi + new Vector2(2));
            minimum = Vector2.Min(minimum, boxes[index].Min);
            maximum = Vector2.Max(maximum, boxes[index].Max);
        }

        if (!float.IsFinite(minimum.X) || !float.IsFinite(minimum.Y) || !float.IsFinite(maximum.X) || !float.IsFinite(maximum.Y) || Vector2.Max(Vector2.Abs(minimum), Vector2.Abs(maximum)).LengthSquared() > 1e16f)
        {
            throw new NotSupportedException("The comparison region index requires finite, bounded geometry.");
        }

        int size = 64;
        while (true)
        {
            long references = 0;
            foreach ((Vector2 lo, Vector2 hi) in boxes)
            {
                long columns = (long)MathF.Floor(hi.X / size) - (long)MathF.Floor(lo.X / size) + 1;
                long rows = (long)MathF.Floor(hi.Y / size) - (long)MathF.Floor(lo.Y / size) + 1;
                references += columns * rows;
            }

            double cells = Math.Ceiling(((maximum.X - minimum.X) / size) + 1) * Math.Ceiling(((maximum.Y - minimum.Y) / size) + 1);
            if (cells <= 4096 && references <= Math.Max(4096L, (long)boxes.Length * 32))
            {
                break;
            }

            size *= 2;
        }

        var bins = new SortedDictionary<(int Y, int X), List<int>>();
        for (int index = 0; index < boxes.Length; index++)
        {
            (Vector2 lo, Vector2 hi) = boxes[index];
            int x0 = (int)MathF.Floor(lo.X / size), x1 = (int)MathF.Floor(hi.X / size);
            int y0 = (int)MathF.Floor(lo.Y / size), y1 = (int)MathF.Floor(hi.Y / size);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (!bins.TryGetValue((y, x), out List<int>? indices))
                    {
                        bins.Add((y, x), indices = []);
                    }

                    indices.Add(index);
                }
            }
        }

        return bins.Select(bin =>
        {
            Vector2 lo = new(float.PositiveInfinity), hi = new(float.NegativeInfinity);
            foreach (int index in bin.Value)
            {
                lo = Vector2.Min(lo, boxes[index].Min);
                hi = Vector2.Max(hi, boxes[index].Max);
            }

            int x = bin.Key.X * size, y = bin.Key.Y * size;
            float left = MathF.Max(x, MathF.Floor(lo.X)), top = MathF.Max(y, MathF.Floor(lo.Y));
            float right = MathF.Min(x + size, MathF.Ceiling(hi.X)), bottom = MathF.Min(y + size, MathF.Ceiling(hi.Y));
            return new Region(x, y, size, bin.Value.ToArray(), new(left, top, right - left, bottom - top));
        }).ToArray();
    }

    internal sealed record Region(int X, int Y, int Size, int[] Primitives, Vector4 Bounds);
}
