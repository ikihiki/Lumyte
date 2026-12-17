using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Single-paint line softness with alpha, clips, dashes and retained replay.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Imported blur retains solid interiors, soft edges and finite support at three DPI scales.</summary>
    /// <returns>Native and retained complete-buffer comparisons.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task LineBlurPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (bool dashed in new[] { false, true })
        {
            string dash = dashed ? ",\"line-dasharray\":[2,2]" : string.Empty;
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"bg\",\"type\":\"background\",\"paint\":{\"background-color\":\"black\"}},{\"id\":\"road\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"filter\":[\"==\",\"kind\",\"straight\"],\"paint\":{\"line-width\":16,\"line-blur\":[\"literal\",4],\"line-color\":\"white\",\"line-opacity\":0.5" + dash + "}}]}";
            MapStyle style = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm");
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("line-blur-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
            await using var map = new MapSession(manager, new CartographicTiles(), style, new(), [new(0, 0, 0)]);
            map.SetViewport(new(512, 128));
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (map.PublishedTiles != 1)
            {
                map.Advance();
                await Task.Delay(1, deadline.Token);
            }

            var canvas = new Canvas2D();
            canvas.Begin();
            map.Record(canvas);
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
                Pixel(pixels, dpi, 16, 64, 188, 188, 188);
                Pixel(pixels, dpi, 16, 78, 0, 0, 0);
                int offset = (((int)(72 * dpi) * (int)(512 * dpi)) + (int)(16 * dpi)) * 4;
                Assert.InRange(pixels[offset], (byte)60, (byte)180);
                Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
                if (dashed)
                {
                    Pixel(pixels, dpi, 48, 64, 0, 0, 0);
                }
            }
        }

        // A self-crossing subpath remains one painted mask, not sixteen translucent paint layers.
        var crossing = new PathBuilder2D();
        crossing.MoveTo(new(100, 20));
        crossing.LineTo(new(140, 100));
        crossing.LineTo(new(100, 100));
        crossing.LineTo(new(140, 20));
        var crossCanvas = new Canvas2D();
        crossCanvas.Begin();
        crossCanvas.FillRect(new(0, 0, 512, 128), PaintGraph2D.Solid(new(0, 0, 0, 1)));
        crossCanvas.StrokePath(crossing.Build(), PaintGraph2D.Solid(new(1, 1, 1, 0.5f)), new StrokeStyle2D { Width = 16, EdgeSoftness = 4, Cap = LineCap2D.Round, Join = LineJoin2D.Round });
        byte[] crossPixels = await RenderAsync(device, crossCanvas.End(), null, 1);
        Pixel(crossPixels, 1, 120, 60, 188, 188, 188);
    }
}
