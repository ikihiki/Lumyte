using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

// Disjoint device-space rectangles conservatively covering the geometry. The
// GPU still evaluates the original shape and all sixteen samples in boundary
// cells; fully interior fill cells require no edge evaluation.
internal static class GeometryDraws2D
{
    private const int Tile = 8;

    internal static bool CanPartition(ScissorRect bounds) => (ulong)bounds.Width * bounds.Height >= 256
        && (((ulong)bounds.Width + Tile - 1) / Tile) * (((ulong)bounds.Height + Tile - 1) / Tile) <= 65536;

    internal static GeometryDraw2D[]? Build(DrawingProgram2D program, uint root, DrawingCommand2D command, ScissorRect bounds, Matrix3x2 pixels)
    {
        if ((AppContext.TryGetSwitch("Lumyte.Drawing2D.DisableGeometryIndex", out bool disabled) && disabled)
            || command is not (StrokePathCommand2D or FillPathCommand2D) || !CanPartition(bounds))
        {
            return null;
        }

        DrawingInstruction terminal = program.Instructions[(int)root];
        if (terminal.Kind is 16 or 17)
        {
            terminal = program.Instructions[(int)terminal.First];
        }

        if (terminal.Kind != 11)
        {
            return null;
        }

        DrawingInstruction shape = program.Instructions[(int)terminal.First];
        bool analytic = (shape.Mode & StrokeGeometry2D.Analytic) != 0;
        int tile = analytic ? 16 : Tile;
        if (shape.Kind is not (4 or 5))
        {
            return null;
        }

        int first = (int)shape.First, count = (int)shape.Count;
        if ((shape.Mode & GeometryIndex2D.Indexed) != 0)
        {
            Vector4 header = program.Data[first + 1];
            count = (int)BitConverter.SingleToUInt32Bits(header.W);
            first += (int)BitConverter.SingleToUInt32Bits(header.Z);
        }

        Matrix3x2 transform = command.State.Transform * pixels;
        int columns = checked(((int)bounds.Width + tile - 1) / tile);
        int rows = checked(((int)bounds.Height + tile - 1) / tile);
        if ((long)columns * rows > 65536)
        {
            return null;
        }

        bool[] touched = new bool[columns * rows];
        List<uint>?[] triangles = shape.Kind == 5 ? new List<uint>?[touched.Length] : [];
        (Vector2 A, Vector2 B)[] edges = shape.Kind == 4 ? new (Vector2 A, Vector2 B)[count] : [];
        for (int i = 0; i < count; i++)
        {
            bool capsules = analytic && program.Data[first + (i * 3) + 2].W != 2;
            Vector4 data = program.Data[first + (i * (shape.Kind == 5 ? 3 : 1))];
            var a = Vector2.Transform(new(data.X, data.Y), transform);
            Vector2 b, c;
            Vector2 extent = Vector2.Zero;
            if (capsules)
            {
                b = Vector2.Transform(new(data.Z, data.W), transform);
                c = b;
            }
            else if (shape.Kind == 5)
            {
                Vector4 second = program.Data[first + (i * 3) + 1], third = program.Data[first + (i * 3) + 2];
                b = Vector2.Transform(new(second.X, second.Y), transform);
                c = Vector2.Transform(new(third.X, third.Y), transform);
            }
            else
            {
                b = Vector2.Transform(new(data.Z, data.W), transform);
                c = b;
                edges[i] = (a, b);
            }

            if (!Finite(a) || !Finite(b) || !Finite(c))
            {
                return null;
            }

            Vector2 lo = Vector2.Min(a, Vector2.Min(b, c)) - Vector2.One;
            Vector2 hi = Vector2.Max(a, Vector2.Max(b, c)) + Vector2.One;
            if (capsules)
            {
                float radius = program.Data[first + (i * 3) + 1].X;
                extent = new(
                    radius * MathF.Sqrt((transform.M11 * transform.M11) + (transform.M21 * transform.M21)),
                    radius * MathF.Sqrt((transform.M12 * transform.M12) + (transform.M22 * transform.M22)));
                lo -= extent;
                hi += extent;
            }

            if (hi.X < bounds.X || hi.Y < bounds.Y || lo.X > bounds.X + bounds.Width || lo.Y > bounds.Y + bounds.Height)
            {
                continue;
            }

            int x0 = Cell(lo.X, bounds.X, columns, tile), x1 = Cell(hi.X, bounds.X, columns, tile);
            int y0 = Cell(lo.Y, bounds.Y, rows, tile), y1 = Cell(hi.Y, bounds.Y, rows, tile);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 min = new(bounds.X + (x * tile) - 1, bounds.Y + (y * tile) - 1);
                    Vector2 max = min + new Vector2(tile + 2);
                    if (Intersects(a, b, c, min - extent, max + extent))
                    {
                        touched[(y * columns) + x] = true;
                        if (shape.Kind == 5)
                        {
                            (triangles[(y * columns) + x] ??= []).Add((uint)i);
                        }
                    }
                }
            }
        }

        var draws = new List<GeometryDraw2D>();
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                bool boundary = touched[(y * columns) + x];
                if (!boundary && (shape.Kind == 5 || !Inside(edges, new(bounds.X + (x * tile) + 0.5f, bounds.Y + (y * tile) + 0.5f), (shape.Mode & 1) != 0)))
                {
                    continue;
                }

                uint left = bounds.X + (uint)(x * tile), top = bounds.Y + (uint)(y * tile);
                draws.Add(new(new(left, top, Math.Min((uint)tile, bounds.X + bounds.Width - left), Math.Min((uint)tile, bounds.Y + bounds.Height - top)), !boundary, shape.Kind == 5 ? triangles[(y * columns) + x]!.ToArray() : null));
            }
        }

        return draws.ToArray();
    }

    private static bool Finite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && MathF.Abs(value.X) < 1e7f && MathF.Abs(value.Y) < 1e7f;

    private static int Cell(float value, uint origin, int count, int tile) => Math.Clamp((int)Math.Floor(((double)value - origin) / tile), 0, count - 1);

    private static bool Inside((Vector2 A, Vector2 B)[] edges, Vector2 p, bool evenOdd)
    {
        int winding = 0;
        foreach ((Vector2 a, Vector2 b) in edges)
        {
            double side = (((double)b.X - a.X) * (p.Y - a.Y)) - (((double)b.Y - a.Y) * (p.X - a.X));
            if (a.Y <= p.Y && b.Y > p.Y && side > 0)
            {
                winding++;
            }

            if (b.Y <= p.Y && a.Y > p.Y && side < 0)
            {
                winding--;
            }
        }

        return evenOdd ? (Math.Abs(winding) & 1) != 0 : winding != 0;
    }

    private static bool Intersects(Vector2 a, Vector2 b, Vector2 c, Vector2 min, Vector2 max)
        => Axis(a, b, a, b, c, min, max) && Axis(b, c, a, b, c, min, max) && Axis(c, a, a, b, c, min, max);

    private static bool Axis(Vector2 start, Vector2 end, Vector2 a, Vector2 b, Vector2 c, Vector2 min, Vector2 max)
    {
        double nx = (double)end.Y - start.Y, ny = (double)start.X - end.X;
        double pa = (nx * a.X) + (ny * a.Y), pb = (nx * b.X) + (ny * b.Y), pc = (nx * c.X) + (ny * c.Y);
        double lo = (nx * (nx < 0 ? max.X : min.X)) + (ny * (ny < 0 ? max.Y : min.Y));
        double hi = (nx * (nx < 0 ? min.X : max.X)) + (ny * (ny < 0 ? min.Y : max.Y));
        return Math.Min(pa, Math.Min(pb, pc)) <= hi && Math.Max(pa, Math.Max(pb, pc)) >= lo;
    }
}
