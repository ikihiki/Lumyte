using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Exercises experimental stroke backends against the ordinary shape API.</summary>
public sealed partial class StrokeMethodGpuTests
{
    private static async Task VerifyPlacementsAsync(IGraphicDevice device)
    {
        var target = new DrawingTargetInfo2D { Description = new() { Width = 256, Height = 160, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource } };
        var builder = new PathBuilder2D();
        builder.MoveTo(new(300, 30));
        builder.LineTo(new(330, 80));
        builder.LineTo(new(380, 30));
        Path2D path = builder.Build();
        Vector2[] offsets = [Vector2.Zero, new(-60.25f, 0.5f), new(-61, 0), new(-62, -0.25f), new(-140.5f, 20.25f), new(-141, -10.25f), new(-142, -10.5f)];
        DrawList2D[] sources = offsets.Select((offset, index) => Drawing(offset, index)).ToArray();
        using var baseline = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.CpuTriangles, partition: false, tuning: false);
        var references = new List<byte[]>();
        foreach (DrawList2D source in sources)
        {
            references.Add((await baseline.RenderFrameAsync(source)).Pixels);
        }

        foreach (bool allRegions in new[] { false, true })
        {
            foreach (StrokeRenderingMethod2D method in new[] { StrokeRenderingMethod2D.CpuTriangles, StrokeRenderingMethod2D.GpuPatches, StrokeRenderingMethod2D.ComputeTiles })
            {
                using var renderer = new StrokeMethodRenderer2D(device, target, method, allRegions: allRegions);
                for (int frame = 0; frame < sources.Length; frame++)
                {
                    StrokeMethodFrameResult2D actual = await renderer.RenderFrameAsync(sources[frame]);
                    bool reused = frame is 1 or 2 or 3 or 5 || (allRegions && frame == 4);
                    Assert.Equal(reused, actual.Preparation.ReusedLayout);
                    if (actual.Preparation.ReusedLayout)
                    {
                        Assert.Equal(64, actual.UploadBytes);
                        Assert.Equal(0, actual.Preparation.DescriptorsMilliseconds);
                    }

                    for (int index = 0; index < actual.Pixels.Length; index++)
                    {
                        double error = Math.Abs(Decode(actual.Pixels[index]) - Decode(references[frame][index]));
                        Assert.True(error <= (1.0 / 16) + 0.008, $"{method}: frame={frame}, byte={index}, error={error}");
                    }
                }
            }
        }

        DrawList2D Drawing(Vector2 offset, int step)
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(0, 0, 256, 160), new SRgba<float>(0, 0, step == 2 ? 0.5f : 0, 1));
            canvas.ClipRect(step switch
            {
                2 => new(230.25f, 10.25f, 25, 100),
                3 => new(0, 0, 0, 0),
                _ => new(0, 0, 256, 160),
            });
            canvas.Translate(offset);
            canvas.StrokePath(path, new SRgba<float>(step == 2 ? 1 : 0, 1, 0, 0.5f), new() { Width = 12, Cap = LineCap2D.Round, Join = LineJoin2D.Round });
            if (step == 6)
            {
                canvas.FillRect(new(300, 50, 30, 30), new SRgba<float>(1, 0, 0, 1));
            }

            return canvas.End();
        }

        static double Decode(byte value)
        {
            double v = value / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
    }

    private static async Task VerifyMethodsAsync(IGraphicDevice device, float dpi = 1)
    {
        var target = new DrawingTargetInfo2D { PixelScale = dpi, Description = new() { Width = (uint)(256 * dpi), Height = (uint)(160 * dpi), Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource } };
        foreach (LineJoin2D join in new[] { LineJoin2D.Round, LineJoin2D.Miter, LineJoin2D.Bevel })
        {
            var builder = new PathBuilder2D();
            builder.MoveTo(new(20, 30));
            builder.LineTo(new(160, 30));
            builder.LineTo(new(75, 110));
            builder.LineTo(new(90, 30));
            Path2D path = builder.Build();
            DrawList2D first = Drawing(Vector2.Zero);
            DrawList2D moved = Drawing(new(0.5f, 0.25f));
            DrawList2D boundary = Drawing(new(-64.5f, 64.25f));
            DrawList2D rebuilt = Drawing(new(-12.5f, -17.75f), 40);
            using var baseline = new StrokeMethodRenderer2D(device, target, StrokeRenderingMethod2D.CpuTriangles, partition: false, tuning: false);
            byte[][] reference = [(await baseline.RenderFrameAsync(first)).Pixels, (await baseline.RenderFrameAsync(moved)).Pixels, (await baseline.RenderFrameAsync(boundary)).Pixels, (await baseline.RenderFrameAsync(rebuilt)).Pixels];
            foreach (StrokeRenderingMethod2D method in Enum.GetValues<StrokeRenderingMethod2D>())
            {
                using var renderer = new StrokeMethodRenderer2D(device, target, method);
                StrokeMethodFrameResult2D initial = await renderer.RenderFrameAsync(first);
                StrokeMethodFrameResult2D repeated = await renderer.RenderFrameAsync(first);
                Assert.Equal(initial.Pixels, repeated.Pixels);
                Assert.Equal(0, repeated.UploadBytes);
                StrokeMethodFrameResult2D translated = await renderer.RenderFrameAsync(moved);
                if (method != StrokeRenderingMethod2D.SparseStrips)
                {
                    Assert.True(translated.UploadBytes < initial.UploadBytes);
                    Assert.True(initial.AtlasPages > 0);
                }
                else
                {
                    Assert.Equal(0, initial.AtlasPages);
                    Assert.True(initial.Strips > 0);
                }

                byte[][] actual = [initial.Pixels, translated.Pixels, (await renderer.RenderFrameAsync(boundary)).Pixels, (await renderer.RenderFrameAsync(rebuilt)).Pixels];
                if (method is StrokeRenderingMethod2D.CpuTriangles or StrokeRenderingMethod2D.SparseStrips)
                {
                    using var referenceRenderer = new StrokeMethodRenderer2D(device, target, method, tuning: false);
                    Assert.Equal((await referenceRenderer.RenderFrameAsync(first)).Pixels, initial.Pixels);
                    Assert.Equal((await referenceRenderer.RenderFrameAsync(moved)).Pixels, translated.Pixels);
                }

                {
                    for (int frame = 0; frame < actual.Length; frame++)
                    {
                        for (int index = 0; index < actual[frame].Length; index++)
                        {
                            // One boundary sample plus sRGB quantization; interior/order errors fail.
                            double error = Math.Abs(Decode(actual[frame][index]) - Decode(reference[frame][index]));
                            Assert.True(error <= (1.0 / 16) + 0.008, $"{method}/{join}: frame={frame}, byte={index}, actual={actual[frame][index]}, expected={reference[frame][index]}");
                        }
                    }
                }

                // Each stroke paints once, then the red stroke covers the green in painter order.
                int interior = (((int)(31 * dpi) * (int)(256 * dpi)) + (int)(90 * dpi)) * 4;
                Assert.InRange(initial.Pixels[interior], 136, 138);
                Assert.InRange(initial.Pixels[interior + 1], 164, 166);
                Assert.Equal(255, initial.Pixels[interior + 3]);
            }

            DrawList2D Drawing(Vector2 offset, float width = 12)
            {
                var canvas = new Canvas2D();
                canvas.Begin();
                canvas.FillRect(new(0, 0, 256, 160), new SRgba<float>(0, 0, 0, 1));
                canvas.ClipRect(new(15.25f, 20.5f, 155, 100));
                canvas.Translate(offset);
                canvas.StrokePath(path, new SRgba<float>(0, 1, 0, 0.5f), new() { Width = width, Cap = join == LineJoin2D.Round ? LineCap2D.Round : LineCap2D.Square, Join = join });
                canvas.StrokePath(path, new SRgba<float>(1, 0, 0, 0.25f), new() { Width = 3, Cap = LineCap2D.Butt, Join = join });
                return canvas.End();
            }
        }

        static double Decode(byte value)
        {
            double v = value / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
    }
}
