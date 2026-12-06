using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Own 2D rounded polygon foundation for future meter-based style corner integration.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Rounded outer/hole contours retain winding, corner exclusion and retained replay at three DPI scales.</summary>
    /// <returns>Six actual native readbacks; no claim of MapLibre meter-property integration.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task RoundedPolygonPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        var path = new PathBuilder2D();
        path.AddRoundedPolygon([new(32, 32), new(96, 32), new(96, 96), new(32, 96)], 16);
        path.AddRoundedPolygon([new(48, 48), new(48, 80), new(80, 80), new(80, 48)], 8);
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 512, 128), PaintGraph2D.Solid(new(0, 0, 0, 1)));
        canvas.FillPath(path.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)));
        DrawList2D draw = canvas.End();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            var replay = new Canvas2D();
            replay.Begin();
            replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
            replay.Replay(draw);
            byte[] pixels = await RenderAsync(device, replay.End(), null, dpi);
            Pixel(pixels, dpi, 33, 33, 0, 0, 0);
            Pixel(pixels, dpi, 40, 40, 255, 255, 255);
            Pixel(pixels, dpi, 49, 49, 255, 255, 255);
            Pixel(pixels, dpi, 40, 64, 255, 255, 255);
            Pixel(pixels, dpi, 64, 64, 0, 0, 0);
            Pixel(pixels, dpi, 30, 64, 0, 0, 0);
            using var scene = new DrawingScene2D();
            DrawingNodeId2D node = scene.Insert(scene.Root, 0, draw);
            scene.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
            using DrawingSceneReadLease2D borrow = scene.Borrow();
            Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
        }
    }
}
