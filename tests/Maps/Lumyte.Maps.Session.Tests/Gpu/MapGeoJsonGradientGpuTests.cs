using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared GeoJSON gradients connect source fractions to native paint and ordinary Session ownership.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Imported line-gradient reaches source metrics, dynamic opacity, translation and retained pixels.</summary>
    /// <returns>Six actual readbacks and completed Session stop checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task InlineGeoJsonGradientPixelsAsync()
    {
        string json = """{"version":8,"sources":{"route":{"type":"geojson","lineMetrics":true,"attribution":"Inline synthetic source","data":{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road"},"geometry":{"type":"LineString","coordinates":[[-45,0],[0,0],[45,0]]}}]}}},"layers":[{"id":"bg","type":"background","paint":{"background-color":"black"}},{"id":"road","type":"line","source":"route","filter":["==","name","Road"],"paint":{"line-width":["case",["has","name"],8,2],"line-color":"#00000000","line-gradient":["interpolate",["linear"],["line-progress"],0,"red",1,"blue"],"line-opacity":["case",["has","name"],0.5,1],"line-translate":[12,-4],"line-blur":1}}]}""";
        var prepared = GeoJsonLineStylePreparation.Create(json, "route", "inline-native", "v1", new("inline-native"), "fallback");
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("inline-geo-style", new GeoJsonLineSource(prepared.Registration), [new GeoJsonLineResourceStage(prepared.Registration)], memory, new Runtime());
        await using var map = new MapSession(manager, prepared.Tiles, prepared.Style, new(), [new(0, 0, 0)]);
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
        using var device = VulkanDevice.Create();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            var replay = new Canvas2D();
            replay.Begin();
            replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
            replay.Replay(draw);
            byte[] pixels = await RenderAsync(device, replay.End(), null, dpi);
            int midpoint = (((int)(60 * dpi) * (int)(512 * dpi)) + (int)(268 * dpi)) * 4;
            Assert.InRange((int)pixels[midpoint], 88, 96);
            Assert.InRange((int)pixels[midpoint + 2], 88, 96);
            Pixel(pixels, dpi, 256, 80, 0, 0, 0);
            Pixel(pixels, dpi, 180, 64, 0, 0, 0);
            Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
        }

        await map.DisposeAsync();
        Assert.Equal(0, map.PublishedTiles);
    }
}
