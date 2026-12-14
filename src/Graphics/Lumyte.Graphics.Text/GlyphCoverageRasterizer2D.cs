using System.Buffers;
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
        int stride = checked(columns * Samples);
        int sampleRows = checked(rows * Samples);
        int length = checked(stride * sampleRows);
        Sample[] buffer = ArrayPool<Sample>.Shared.Rent(length);
        try
        {
            Span<Sample> samples = buffer.AsSpan(0, length);
            samples.Clear();
            var origin = new Vector2(left, top);
            foreach (PathFlattening2D.Contour contour in PathFlattening2D.Flatten(shape.Outline, Matrix3x2.CreateScale(scale), maximumPoints: 2048, precision: 2))
            {
                for (int i = 0; i < contour.Points.Count; i++)
                {
                    Vector2 a = (contour.Points[i] * scale) - origin;
                    Vector2 b = (contour.Points[(i + 1) % contour.Points.Count] * scale) - origin;
                    Accumulate(samples, stride, sampleRows, a, b, radius);
                }
            }

            byte[] pixels = Resolve(samples, columns, rows, texelBytes);
            return new(columns, rows, new(left / scale, top / scale, width / scale, height / scale), scale, 1, pixels);
        }
        finally
        {
            ArrayPool<Sample>.Shared.Return(buffer);
        }
    }

    // Samples lie at (index + 0.5) / Samples. Winding uses a half-open interval,
    // whereas the stroke distance test includes both ends of its bounding box.
    private static int FirstSample(float value, int limit)
        => Math.Clamp((int)MathF.Ceiling((value * Samples) - 0.5f), 0, limit);

    private static int AfterLastSample(float value, int limit)
        => Math.Clamp((int)MathF.Floor((value * Samples) - 0.5f) + 1, 0, limit);

    private static void Accumulate(Span<Sample> samples, int stride, int rows, Vector2 a, Vector2 b, float radius)
    {
        Vector2 delta = b - a;
        float lengthSquared = delta.LengthSquared();
        if (lengthSquared == 0)
        {
            return;
        }

        // This edge contributes to every sample strictly left of the intersection.
        // Record the signed change once and recover the winding in a right-to-left scan.
        float endY = a.Y + delta.Y;
        int first = FirstSample(Math.Min(a.Y, endY), rows);
        int end = FirstSample(Math.Max(a.Y, endY), rows);
        int direction = delta.Y > 0 ? 1 : -1;
        for (int y = first; y < end; y++)
        {
            float localY = ((y + 0.5f) / Samples) - a.Y;
            float intersection = a.X + (localY * delta.X / delta.Y);
            int right = FirstSample(intersection, stride);
            if (right > 0)
            {
                ref Sample sample = ref samples[(y * stride) + right - 1];
                sample.Crossing = (short)(sample.Crossing + direction);
            }
        }

        if (radius <= 0)
        {
            return;
        }

        int left = FirstSample(Math.Min(a.X, b.X) - radius, stride);
        int rightExclusive = AfterLastSample(Math.Max(a.X, b.X) + radius, stride);
        int top = FirstSample(Math.Min(a.Y, b.Y) - radius, rows);
        int bottom = AfterLastSample(Math.Max(a.Y, b.Y) + radius, rows);
        float invLengthSquared = 1 / lengthSquared;
        float radiusSquared = radius * radius;
        for (int y = top; y < bottom; y++)
        {
            float pointY = (y + 0.5f) / Samples;
            for (int x = left; x < rightExclusive; x++)
            {
                ref Sample sample = ref samples[(y * stride) + x];
                if (sample.Stroke != 0)
                {
                    continue;
                }

                var point = new Vector2((x + 0.5f) / Samples, pointY);
                float t = Math.Clamp(Vector2.Dot(point - a, delta) * invLengthSquared, 0, 1);
                if (Vector2.DistanceSquared(point, a + (delta * t)) <= radiusSquared)
                {
                    sample.Stroke = 1;
                }
            }
        }
    }

    private static byte[] Resolve(ReadOnlySpan<Sample> samples, int columns, int rows, int texelBytes)
    {
        byte[] pixels = new byte[checked(columns * rows * texelBytes)];
        Span<int> windings = stackalloc int[Samples];
        for (int y = 0; y < rows; y++)
        {
            windings.Clear();
            for (int x = columns - 1; x >= 0; x--)
            {
                int fill = 0, stroke = 0;
                for (int sy = 0; sy < Samples; sy++)
                {
                    int winding = windings[sy];
                    int start = ((((y * Samples) + sy) * columns) + x) * Samples;
                    for (int sx = Samples - 1; sx >= 0; sx--)
                    {
                        Sample sample = samples[start + sx];
                        winding += sample.Crossing;
                        fill += winding != 0 ? 1 : 0;
                        stroke += sample.Stroke;
                    }

                    windings[sy] = winding;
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

        return pixels;
    }

    private static byte Encode(int covered) => (byte)(((covered * 255) + (Samples * Samples / 2)) / (Samples * Samples));

    private struct Sample
    {
        // Flattening admits at most 2,048 directed edges across all contours.
        internal short Crossing { get; set; }

        internal byte Stroke { get; set; }
    }
}
