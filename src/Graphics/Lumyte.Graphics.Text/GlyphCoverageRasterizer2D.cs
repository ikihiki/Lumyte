using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text;

/// <summary>Builds device-size glyph coverage for the atlas worker.</summary>
internal static class GlyphCoverageRasterizer2D
{
    private const int Samples = 4;

    internal static UnicodeTextAtlasBlock2D.CellImage Rasterize(GlyphShape2D shape, float scale, float radius, int limit, int texelBytes)
    {
        Rect2D bounds = shape.Outline.ControlBounds;
        float padding = MathF.Ceiling(radius) + 2;
        float left = MathF.Floor(bounds.X * scale) - padding;
        float top = MathF.Floor(bounds.Y * scale) - padding;
        float width = MathF.Ceiling((bounds.X + bounds.Width) * scale) + padding - left;
        float height = MathF.Ceiling((bounds.Y + bounds.Height) * scale) + padding - top;
        if (!float.IsFinite(left) || !float.IsFinite(top) || !(width >= 1 && height >= 1 && width <= limit && height <= limit))
        {
            throw new NotSupportedException("The glyph coverage exceeds the atlas cell size.");
        }

        int columns = (int)width, rows = (int)height;
        var edges = new List<Edge>();
        foreach (PathFlattening2D.Contour contour in PathFlattening2D.Flatten(shape.Outline, Matrix3x2.CreateScale(scale), maximumPoints: 2048, precision: 2))
        {
            for (int i = 0; i < contour.Points.Count; i++)
            {
                var origin = new Vector2(left, top);
                Vector2 a = (contour.Points[i] * scale) - origin;
                Vector2 b = (contour.Points[(i + 1) % contour.Points.Count] * scale) - origin;
                Vector2 delta = b - a;
                float lengthSquared = delta.LengthSquared();
                if (lengthSquared > 0)
                {
                    edges.Add(new(a, delta, 1 / lengthSquared, Vector2.Min(a, b) - new Vector2(radius), Vector2.Max(a, b) + new Vector2(radius)));
                }
            }
        }

        byte[] pixels = new byte[checked(columns * rows * texelBytes)];
        float radiusSquared = radius * radius;
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                int fill = 0, stroke = 0;
                for (int sy = 0; sy < Samples; sy++)
                {
                    for (int sx = 0; sx < Samples; sx++)
                    {
                        var point = new Vector2(x + ((sx + 0.5f) / Samples), y + ((sy + 0.5f) / Samples));
                        bool onStroke = false;
                        int winding = 0;
                        foreach (Edge edge in edges)
                        {
                            float endY = edge.Start.Y + edge.Delta.Y;
                            float localY = point.Y - edge.Start.Y;
                            if (((edge.Start.Y <= point.Y && point.Y < endY) || (endY <= point.Y && point.Y < edge.Start.Y))
                                && point.X < edge.Start.X + (localY * edge.Delta.X / edge.Delta.Y))
                            {
                                winding += edge.Delta.Y > 0 ? 1 : -1;
                            }

                            if (radius > 0 && !onStroke && point.X >= edge.Min.X && point.X <= edge.Max.X && point.Y >= edge.Min.Y && point.Y <= edge.Max.Y)
                            {
                                float t = Math.Clamp(Vector2.Dot(point - edge.Start, edge.Delta) * edge.InvLengthSquared, 0, 1);
                                onStroke = Vector2.DistanceSquared(point, edge.Start + (edge.Delta * t)) <= radiusSquared;
                            }
                        }

                        if (winding != 0)
                        {
                            fill++;
                        }

                        if (onStroke)
                        {
                            stroke++;
                        }
                    }
                }

                int offset = ((y * columns) + x) * texelBytes;
                pixels[offset] = Encode(fill);
                pixels[offset + 1] = Encode(stroke);
                if (texelBytes == 4)
                {
                    pixels[offset + 3] = 255;
                }
            }
        }

        return new(columns, rows, new(left / scale, top / scale, width / scale, height / scale), scale, 1, pixels);
    }

    private static byte Encode(int covered) => (byte)(((covered * 255) + (Samples * Samples / 2)) / (Samples * Samples));

    private readonly record struct Edge(Vector2 Start, Vector2 Delta, float InvLengthSquared, Vector2 Min, Vector2 Max);
}
