using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Graphics.Text.Tests;

/// <summary>Checks glyph scan conversion against an independent per-sample winding and halo test.</summary>
public sealed class GlyphCoverageRasterizerTests
{
    /// <summary>Holes, overlapping strokes and self-intersections use the original 4 by 4 sample grid.</summary>
    /// <param name="scale">Outline scale in device pixels.</param>
    /// <param name="radius">Round halo radius in device pixels.</param>
    /// <param name="texelBytes">Two-channel storage or four-channel fallback.</param>
    [Theory]
    [InlineData(1, 0, 2)]
    [InlineData(1, 0.25f, 4)]
    [InlineData(1.25f, 0.625f, 2)]
    [InlineData(1.7f, 1.375f, 4)]
    [InlineData(3.25f, 2, 2)]
    public void SubpixelCoverageMatchesReference(float scale, float radius, int texelBytes)
    {
        Vector2[][] contours =
        [
            [new(-1.875f, -0.875f), new(9.125f, -0.875f), new(9.125f, 8.375f), new(-1.875f, 8.375f)],
            [new(1.125f, 1.125f), new(1.125f, 6.875f), new(6.375f, 6.875f), new(6.375f, 1.125f)],
            [new(3.375f, 2.125f), new(10.625f, 7.875f), new(10.625f, 7.875f), new(4.125f, 7.875f), new(9.625f, 1.125f)],
            [new(0.375f, 0.125f), new(MathF.BitIncrement(7.125f), 0.125f), new(MathF.BitDecrement(7.125f), 8.125f)],
        ];
        var builder = new PathBuilder2D();
        foreach (Vector2[] contour in contours)
        {
            builder.MoveTo(contour[0]);
            for (int i = 1; i < contour.Length; i++)
            {
                builder.LineTo(contour[i]);
            }

            builder.Close();
        }

        var shape = new GlyphShape2D(builder.Build());
        UnicodeTextAtlasBlock2D.CellImage image = GlyphCoverageRasterizer2D.Rasterize(shape, scale, radius, 64, texelBytes);
        Rect2D bounds = shape.Outline.ControlBounds;
        float padding = MathF.Ceiling(radius) + 2;
        var origin = new Vector2(MathF.Floor(bounds.X * scale) - padding, MathF.Floor(bounds.Y * scale) - padding);
        int width = (int)(MathF.Ceiling((bounds.X + bounds.Width) * scale) + padding - origin.X);
        int height = (int)(MathF.Ceiling((bounds.Y + bounds.Height) * scale) + padding - origin.Y);
        Assert.Equal(width, image.Width);
        Assert.Equal(height, image.Height);
        Assert.Equal(new Rect2D(origin.X / scale, origin.Y / scale, width / scale, height / scale), image.PlaneBounds);

        foreach (Vector2[] contour in contours)
        {
            for (int i = 0; i < contour.Length; i++)
            {
                contour[i] = (contour[i] * scale) - origin;
            }
        }

        byte[] expected = Reference(contours, width, height, radius, texelBytes);
        Assert.Equal(expected, image.Pixels.ToArray());
    }

    /// <summary>More than 255 same-direction crossings must still produce a solid nonzero fill.</summary>
    [Fact]
    public void CoincidentContoursPreserveWindingMagnitude()
    {
        var builder = new PathBuilder2D();
        for (int i = 0; i < 256; i++)
        {
            builder.MoveTo(Vector2.Zero);
            builder.LineTo(new(2, 0));
            builder.LineTo(new(2, 2));
            builder.LineTo(new(0, 2));
            builder.Close();
        }

        UnicodeTextAtlasBlock2D.CellImage image = GlyphCoverageRasterizer2D.Rasterize(new(builder.Build()), 1, 0, 64, 2);
        Assert.Equal(255, image.Pixels.Span[((2 * image.Width) + 2) * 2]);
    }

    private static byte[] Reference(Vector2[][] contours, int width, int height, float radius, int texelBytes)
    {
        byte[] pixels = new byte[width * height * texelBytes];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int fill = 0, halo = 0;
                for (int sy = 0; sy < 4; sy++)
                {
                    for (int sx = 0; sx < 4; sx++)
                    {
                        var point = new Vector2(x + ((sx + 0.5f) / 4), y + ((sy + 0.5f) / 4));
                        int winding = 0;
                        bool stroke = false;
                        foreach (Vector2[] contour in contours)
                        {
                            for (int i = 0; i < contour.Length; i++)
                            {
                                Vector2 a = contour[i], b = contour[(i + 1) % contour.Length];
                                Vector2 delta = b - a;
                                float lengthSquared = delta.LengthSquared();
                                if (lengthSquared == 0)
                                {
                                    continue;
                                }

                                float endY = a.Y + delta.Y;
                                if ((a.Y <= point.Y) != (endY <= point.Y) && point.X < a.X + ((point.Y - a.Y) * delta.X / delta.Y))
                                {
                                    winding += delta.Y > 0 ? 1 : -1;
                                }

                                if (radius > 0 && !stroke
                                    && point.X >= Math.Min(a.X, b.X) - radius && point.X <= Math.Max(a.X, b.X) + radius
                                    && point.Y >= Math.Min(a.Y, b.Y) - radius && point.Y <= Math.Max(a.Y, b.Y) + radius)
                                {
                                    float t = Math.Clamp(Vector2.Dot(point - a, delta) * (1 / lengthSquared), 0, 1);
                                    stroke = Vector2.DistanceSquared(point, a + (delta * t)) <= radius * radius;
                                }
                            }
                        }

                        fill += winding != 0 ? 1 : 0;
                        halo += stroke ? 1 : 0;
                    }
                }

                int offset = ((y * width) + x) * texelBytes;
                pixels[offset] = (byte)(((fill * 255) + 8) / 16);
                pixels[offset + 1] = (byte)(((halo * 255) + 8) / 16);
                if (texelBytes == 4)
                {
                    pixels[offset + 3] = 255;
                }
            }
        }

        return pixels;
    }
}
