using System.Numerics;
using System.Text;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Explicit portable GeoJSON source-to-native pipeline, not automatic MapLibre source/style import.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Private registered input reaches a schema-bound Session and native/retained pixels at three DPI scales.</summary>
    /// <returns>Actual manager, revision admission and six native readbacks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task GeoJsonRegisteredSourcePixelsAsync()
    {
        byte[] input = Encoding.UTF8.GetBytes("""{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road"},"geometry":{"type":"LineString","coordinates":[[-45,0],[0,0],[45,0]]}}]}""");
        var registration = new GeoJsonLineRegistration("native-geo", "v1", new("native-geo"), "roads", input, true);
        input.AsSpan().Clear();
        var tiles = new GeoJsonLineTileSet(registration, "synthetic GeoJSON source");
        var style = new MapStyle(GeoJsonLineRegistration.SchemaId, "v1", new(0, 0, 0, 1), [new("roads", new(0, 0, 1, 1), new StrokeStyle2D { Width = 8 })]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("native-geo-source", new GeoJsonLineSource(registration), [new GeoJsonLineResourceStage(registration)], memory, new Runtime());
        await using var map = new MapSession(manager, tiles, style, new(), [new(0, 0, 0)]);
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
            Pixel(pixels, dpi, 256, 64, 0, 0, 255);
            Pixel(pixels, dpi, 256, 80, 0, 0, 0);
            Pixel(pixels, dpi, 180, 64, 0, 0, 0);
            Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
        }

        await map.DisposeAsync();
        Assert.Equal(0, map.PublishedTiles);
    }
}
