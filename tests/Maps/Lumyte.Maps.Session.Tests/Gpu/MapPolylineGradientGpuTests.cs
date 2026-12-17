using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Own 2D arclength gradient foundation; not yet a MapLibre line-gradient importer.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Arclength continues around a bend with encoded-sRGB colors, opacity and retained affine replay.</summary>
    /// <returns>Twelve native readbacks, including both direct and graph-nested gradient leaves.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task PolylineGradientPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (bool opacity in new[] { false, true })
        {
            var paint = PaintGraph2D.PolylineGradient([new(32, 32), new(224, 32), new(224, 96)], [new(0, new(1, 0, 0, 1)), new(1, new(0, 0, 1, 1))], true);
            if (opacity)
            {
                paint = PaintGraph2D.Opacity(0.5f, paint);
            }

            var path = new PathBuilder2D();
            path.MoveTo(new(32, 32));
            path.LineTo(new(224, 32));
            path.LineTo(new(224, 96));
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(0, 0, 512, 128), PaintGraph2D.Solid(new(0, 0, 0, 1)));
            canvas.StrokePath(path.Build(), paint, new StrokeStyle2D { Width = 12, Cap = LineCap2D.Round, Join = LineJoin2D.Round, EdgeSoftness = 1 });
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
                if (!opacity)
                {
                    ColorNear(pixels, dpi, 96, 32, 191, 0, 64);
                    ColorNear(pixels, dpi, 224, 64, 31, 0, 224);
                }
                else
                {
                    int offset = (((int)(32 * dpi) * (int)(512 * dpi)) + (int)(96 * dpi)) * 4;
                    Assert.InRange(pixels[offset], (byte)130, (byte)145);
                    Assert.InRange(pixels[offset + 2], (byte)38, (byte)48);
                }

                Pixel(pixels, dpi, 128, 64, 0, 0, 0);
                Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
            }
        }

        static void ColorNear(byte[] pixels, float dpi, int x, int y, int red, int green, int blue)
        {
            int offset = (((int)(y * dpi) * (int)(512 * dpi)) + (int)(x * dpi)) * 4;
            Assert.InRange((int)pixels[offset], red - 3, red + 3);
            Assert.InRange((int)pixels[offset + 1], Math.Max(0, green - 3), green + 3);
            Assert.InRange((int)pixels[offset + 2], blue - 3, blue + 3);
        }
    }
}
