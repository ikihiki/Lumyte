using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Own 2D rounded polygon foundation for future meter-based style corner integration.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Meter-based style rounding reaches actual polygon/hole rasterization with retained equality.</summary>
    /// <returns>Three native DPI readbacks and retained replays.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task RoundedFillStylePixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("rounded-style-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
        string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"background","type":"background","paint":{"background-color":"black"}},{"id":"area","type":"fill","source":"osm","source-layer":"parks","paint":{"fill-rounded-corner-distance":["literal",1500000],"fill-color":["case",["has","name"],"white","red"]}}]}""";
        MapStyle style = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm");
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
        retained.Insert(retained.Root, 0, draw);
        using DrawingSceneReadLease2D borrow = retained.Borrow();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            byte[] pixels = await RenderAsync(device, draw, null, dpi);
            Pixel(pixels, dpi, 129, 1, 0, 0, 0);
            Pixel(pixels, dpi, 160, 32, 255, 255, 255);
            Pixel(pixels, dpi, 256, 64, 0, 0, 0);
            Pixel(pixels, dpi, 225, 49, 255, 255, 255);
            Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
        }
    }

    /// <summary>Rounded outer/hole contours retain winding, corner exclusion and retained replay at three DPI scales.</summary>
    /// <returns>Six actual native readbacks; no claim of MapLibre meter-property integration.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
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
