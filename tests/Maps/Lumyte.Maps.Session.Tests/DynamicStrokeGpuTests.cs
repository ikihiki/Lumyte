using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Independent coverage checks for dynamic stroke evaluation.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Analytic round strokes match an independent sixteen-sample capsule-union oracle.</summary>
    /// <returns>The real GPU pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task DynamicStrokeMatchesCapsuleOracleAsync()
    {
        using var device = VulkanDevice.Create();
        await VerifyDynamicStrokeAsync(device);
        await VerifyAngularStrokeAsync(device);
    }

    /// <summary>The same analytic stroke and disjoint-cell route works on native WebGPU.</summary>
    /// <returns>The real GPU pixel verification.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task DynamicStrokeMatchesWebGpuCapsuleOracleAsync()
    {
        using var device = WgpuDevice.Create();
        await VerifyDynamicStrokeAsync(device);
        await VerifyAngularStrokeAsync(device);
    }

    private static async Task VerifyDynamicStrokeAsync(IGraphicDevice device)
    {
        Vector2[] points = [new(22, 24), new(92, 24), new(92, 78), new(22, 24)];
        foreach (float dpi in new[] { 1f, 2f })
        {
            foreach (int placement in new[] { 0, 1, 2 })
            {
                var canvas = new Canvas2D();
                canvas.Begin();
                canvas.FillRect(new(0, 0, 512, 128), new SRgba<float>(0, 0, 0, 1));
                canvas.ClipRect(new(20, 20, 90, 65));
                Matrix3x2 transform = placement switch
                {
                    1 => new(-1, 0, 0, 1, 124.5f, 0.25f),
                    2 => new(1.1f, 0.1f, 0.2f, 0.8f, 1.5f, 5.25f),
                    _ => Matrix3x2.CreateTranslation(0.5f, 0.25f),
                };
                canvas.ConcatTransform(transform);
                var builder = new PathBuilder2D();
                builder.MoveTo(points[0]);
                foreach (Vector2 point in points.Skip(1))
                {
                    builder.LineTo(point);
                }

                Path2D path = builder.Build(PathOptimizationHints2D.ReuseGeometry | PathOptimizationHints2D.PreferLowPreparationCost);
                canvas.StrokePath(path, new SRgba<float>(0, 1, 0, 0.5f), new() { Width = 12, Cap = LineCap2D.Round, Join = LineJoin2D.Round });
                DrawList2D drawing = canvas.End();
                byte[] pixels = await RenderAsync(device, drawing, null, dpi);
                using var scene = new DrawingScene2D();
                scene.Insert(scene.Root, 0, drawing);
                using DrawingSceneReadLease2D borrow = scene.Borrow();
                Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
                Matrix3x2.Invert(transform, out Matrix3x2 inverse);
                for (int y = 0; y < (int)(112 * dpi); y++)
                {
                    for (int x = 0; x < (int)(120 * dpi); x++)
                    {
                        int minimumHits = 0, maximumHits = 0;
                        for (int sy = 0; sy < 4; sy++)
                        {
                            for (int sx = 0; sx < 4; sx++)
                            {
                                var root = new Vector2((x + ((sx + 0.5f) / 4)) / dpi, (y + ((sy + 0.5f) / 4)) / dpi);
                                if (root.X < 20 || root.X >= 110 || root.Y < 20 || root.Y >= 85)
                                {
                                    continue;
                                }

                                var p = Vector2.Transform(root, inverse);
                                double squaredDistance = Enumerable.Range(1, points.Length - 1).Min(i => DistanceSquared(p, points[i - 1], points[i]));

                                // Only samples within 0.0001 local units of the boundary may round either way.
                                if (squaredDistance < 36 - 0.001)
                                {
                                    minimumHits++;
                                }

                                if (squaredDistance <= 36 + 0.001)
                                {
                                    maximumHits++;
                                }
                            }
                        }

                        int offset = ((y * (int)(512 * dpi)) + x) * 4;
                        int low = Math.Max(0, Green(minimumHits) - 1), high = Math.Min(255, Green(maximumHits) + 1);
                        Assert.True(pixels[offset + 1] >= low && pixels[offset + 1] <= high, $"dpi={dpi}, placement={placement}, pixel=({x},{y}), expected={low}..{high}, actual={pixels[offset + 1]}");
                        Assert.Equal(0, pixels[offset]);
                        Assert.Equal(0, pixels[offset + 2]);
                        Assert.Equal(255, pixels[offset + 3]);
                    }
                }
            }
        }

        static byte Green(int hits)
        {
            double linear = hits / 32.0;
            return (byte)Math.Round(255 * (linear <= 0.0031308 ? 12.92 * linear : (1.055 * Math.Pow(linear, 1 / 2.4)) - 0.055));
        }

        static double DistanceSquared(Vector2 p, Vector2 a, Vector2 b)
        {
            double dx = (double)b.X - a.X, dy = (double)b.Y - a.Y;
            double t = Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / ((dx * dx) + (dy * dy)), 0, 1);
            double x = p.X - a.X - (t * dx), y = p.Y - a.Y - (t * dy);
            return (x * x) + (y * y);
        }
    }

    private static async Task VerifyAngularStrokeAsync(IGraphicDevice device)
    {
        foreach (LineCap2D cap in new[] { LineCap2D.Butt, LineCap2D.Square })
        {
            foreach (LineJoin2D join in new[] { LineJoin2D.Miter, LineJoin2D.Bevel })
            {
                byte[] reference = await RenderStrokeAsync(PathOptimizationHints2D.None);
                byte[] actual = await RenderStrokeAsync(PathOptimizationHints2D.PreferLowPreparationCost);
                Assert.Equal(reference, actual);

                async Task<byte[]> RenderStrokeAsync(PathOptimizationHints2D hints)
                {
                    var builder = new PathBuilder2D();
                    builder.MoveTo(new(25, 30));
                    builder.LineTo(new(95, 30));
                    builder.LineTo(new(95, 90));
                    builder.LineTo(new(40, 50));
                    var canvas = new Canvas2D();
                    canvas.Begin();
                    canvas.FillRect(new(0, 0, 512, 128), new SRgba<float>(0, 0, 0, 1));
                    canvas.ClipRect(new(20, 20, 90, 85));
                    canvas.Translate(new(0.5f, 0.25f));
                    canvas.StrokePath(builder.Build(hints), new SRgba<float>(0, 1, 0, 0.5f), new() { Width = 12, Cap = cap, Join = join });
                    return await RenderAsync(device, canvas.End(), null, 1);
                }
            }
        }
    }
}
