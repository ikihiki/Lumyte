using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Original source fractions, not local arclength or renormalized clipped ranges, determine native gradient colors.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Nonuniform clipped source fractions survive direct/opacity graphs and retained affine replay.</summary>
    /// <returns>Twelve real native readbacks at three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task OriginalSourceGradientPixelsAsync()
    {
        var gradient = new MapLineGradient(MapStyleExpression.ParseLineGradient("[\"interpolate\",[\"linear\"],[\"line-progress\"],0,\"red\",1,\"blue\"]"));
        var metrics = new MapLineMetrics([0.2, 0.7, 0.8], 1);
        Assert.False(metrics.CoversCompleteComponent);
        using var device = VulkanDevice.Create();
        foreach (float opacity in new[] { 1f, 0.5f })
        {
            PaintGraph2D paint = gradient.CreatePaint([new(32, 32), new(224, 32), new(224, 96)], metrics, opacity);
            var path = new PathBuilder2D();
            path.MoveTo(new(32, 32));
            path.LineTo(new(224, 32));
            path.LineTo(new(224, 96));
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(0, 0, 512, 128), PaintGraph2D.Solid(new(0, 0, 0, 1)));
            canvas.StrokePath(path.Build(), paint, new StrokeStyle2D { Width = 12, Cap = LineCap2D.Round, Join = LineJoin2D.Round });
            DrawList2D draw = canvas.End();
            using var retained = new DrawingScene2D();
            DrawingNodeId2D node = retained.Insert(retained.Root, 0, draw);
            retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
            using DrawingSceneReadLease2D borrow = retained.Borrow();
            foreach (float dpi in new[] { 1f, 1.5f, 2f })
            {
                var replay = new Canvas2D();
                replay.Begin();
                replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                replay.Replay(draw);
                byte[] pixels = await RenderAsync(device, replay.End(), null, dpi);
                int offset = (((int)(32 * dpi) * (int)(512 * dpi)) + (int)(96 * dpi)) * 4;
                if (opacity == 1)
                {
                    Assert.InRange((int)pixels[offset], 158, 164);
                    Assert.InRange((int)pixels[offset + 2], 91, 97);
                    int vertical = (((int)(64 * dpi) * (int)(512 * dpi)) + (int)(224 * dpi)) * 4;
                    Assert.InRange((int)pixels[vertical], 61, 67);
                    Assert.InRange((int)pixels[vertical + 2], 188, 194);
                }
                else
                {
                    Assert.InRange((int)pixels[offset], 110, 125);
                    Assert.InRange((int)pixels[offset + 2], 60, 75);
                }

                Pixel(pixels, dpi, 128, 64, 0, 0, 0);
                Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
            }
        }
    }
}
