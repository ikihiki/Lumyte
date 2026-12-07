using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

// Produces non-overlapping coverage rectangles from interval boundary events.
internal static class StrokeStripRasterizer2D
{
    internal static void Emit(Vector4[] triangles, Matrix3x2 transform, ScissorRect bounds, NormalizedClip2D clip, Vector4 color, List<Vector4> output, StrokeStripWorkspace2D? workspace = null)
    {
        if (bounds.Width == 0 || bounds.Height == 0)
        {
            return;
        }

        workspace ??= new();
        workspace.Prepare((int)((bounds.Y + bounds.Height) * 4));
        List<(int Start, int End)>?[] rows = workspace.Rows;
        for (int index = 0; index < triangles.Length; index += 3)
        {
            var a = Vector2.Transform(new(triangles[index].X, triangles[index].Y), transform);
            var b = Vector2.Transform(new(triangles[index + 1].X, triangles[index + 1].Y), transform);
            var c = Vector2.Transform(new(triangles[index + 2].X, triangles[index + 2].Y), transform);
            int firstY = Math.Max((int)bounds.Y * 4, (int)Math.Ceiling((Math.Min(a.Y, Math.Min(b.Y, c.Y)) * 4) - 0.5));
            int lastY = Math.Min(((int)(bounds.Y + bounds.Height) * 4) - 1, (int)Math.Floor((Math.Max(a.Y, Math.Max(b.Y, c.Y)) * 4) - 0.5));
            for (int y = firstY; y <= lastY; y++)
            {
                double sampleY = (y + 0.5) / 4;
                if (clip.Kind == NormalizedClipKind2D.Analytic && (sampleY < clip.Samples.Y * 0.25 || sampleY >= clip.Samples.W * 0.25))
                {
                    continue;
                }

                double low = double.PositiveInfinity, high = double.NegativeInfinity;
                Edge(a, b);
                Edge(b, c);
                Edge(c, a);
                if (!double.IsFinite(low))
                {
                    continue;
                }

                if (clip.Kind == NormalizedClipKind2D.Analytic)
                {
                    low = Math.Max(low, clip.Samples.X * 0.25);
                    high = Math.Min(high, Math.BitDecrement(clip.Samples.Z * 0.25));
                }

                int start = Math.Max((int)bounds.X * 4, (int)Math.Ceiling((low * 4) - 0.5));
                int end = Math.Min(((int)(bounds.X + bounds.Width) * 4) - 1, (int)Math.Floor((high * 4) - 0.5));
                if (start <= end)
                {
                    List<(int Start, int End)> intervals = rows[y] ??= [];
                    if (intervals.Count == 0)
                    {
                        workspace.Touched.Add(y);
                    }

                    intervals.Add((start, end));
                }

                void Edge(Vector2 p, Vector2 q)
                {
                    if ((p.Y <= sampleY && q.Y > sampleY) || (q.Y <= sampleY && p.Y > sampleY))
                    {
                        double x = p.X + ((sampleY - p.Y) * ((double)q.X - p.X) / ((double)q.Y - p.Y));
                        low = Math.Min(low, x);
                        high = Math.Max(high, x);
                    }
                }
            }
        }

        List<(int X, int Delta)> events = workspace.Events;
        Dictionary<(int X, int Width, int Hits), int> previous = workspace.Previous, current = workspace.Current;
        workspace.Touched.Sort();
        int lastRow = -1;
        foreach (int row in workspace.Touched)
        {
            int y = row / 4;
            if (y == lastRow)
            {
                continue;
            }

            lastRow = y;
            events.Clear();
            current.Clear();
            for (int sy = 0; sy < 4; sy++)
            {
                List<(int Start, int End)>? intervals = rows[(y * 4) + sy];
                if (intervals is null || intervals.Count == 0)
                {
                    continue;
                }

                intervals.Sort((left, right) => left.Start.CompareTo(right.Start));
                int start = -1, end = -1;
                foreach ((int from, int to) in intervals)
                {
                    if (start < 0 || from > end + 1)
                    {
                        Flush();
                        start = from;
                    }

                    end = Math.Max(end, to);
                }

                Flush();
                void Flush()
                {
                    if (start < 0)
                    {
                        return;
                    }

                    int first = start / 4, last = end / 4;
                    if (first == last)
                    {
                        Add(first, first + 1, end - start + 1);
                    }
                    else
                    {
                        Add(first, first + 1, 4 - (start % 4));
                        Add(first + 1, last, 4);
                        Add(last, last + 1, (end % 4) + 1);
                    }
                }
            }

            events.Sort((left, right) => left.X.CompareTo(right.X));
            int active = 0, run = 0;
            for (int index = 0; index < events.Count;)
            {
                int x = events[index].X, next = active;
                do
                {
                    next += events[index++].Delta;
                }
                while (index < events.Count && events[index].X == x);

                if (next != active)
                {
                    if (active > 0)
                    {
                        (int X, int Width, int Hits) key = (run, x - run, active);
                        if (previous.TryGetValue(key, out int offset) && output[offset].Y + output[offset].W == y)
                        {
                            Vector4 rectangle = output[offset];
                            rectangle.W++;
                            output[offset] = rectangle;
                        }
                        else
                        {
                            offset = output.Count;
                            output.Add(new(run, y, x - run, 1));
                            output.Add(color * (active / 16f));
                        }

                        current.Add(key, offset);
                    }

                    run = x;
                    active = next;
                }
            }

            (previous, current) = (current, previous);
        }

        void Add(int first, int end, int hits)
        {
            if (first < end && hits != 0)
            {
                events.Add((first, hits));
                events.Add((end, -hits));
            }
        }
    }
}
