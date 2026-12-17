using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual line-pattern style import consumes source metrics and borrowed prepared color images.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Four clipped source tiles draw one consistent translucent image stroke, including translated ownership seams.</summary>
    /// <returns>Twelve native readbacks with selected/missing images and exact retained replay at three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task ImportedLinePatternPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await using MapSpriteAtlasOwner owner = await PrepareMixedAtlasAsync(device, false);
        MapTileId[] ids = [new(1, 0, 0), new(1, 1, 0), new(1, 0, 1), new(1, 1, 1)];
        foreach (bool missing in new[] { false, true })
        {
            using var setup = MapSpriteCatalogUse.AcquireUnqualified([owner]);
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"bg\",\"type\":\"background\",\"paint\":{\"background-color\":\"black\"}},{\"id\":\"road\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"paint\":{\"line-pattern\":[\"match\",[\"get\",\"name\"],\"Road\",\"" + (missing ? "absent" : "icon") + "\",\"absent\"],\"line-width\":[\"case\",[\"has\",\"name\"],8,4],\"line-opacity\":{\"type\":\"identity\",\"property\":\"alpha\",\"default\":0.5},\"line-color\":[\"get\",\"unavailable\"],\"line-blur\":1,\"line-translate\":[12,-4]}}]}";
            const string Data = """{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road"},"geometry":{"type":"LineString","coordinates":[[-45,0],[0,0],[45,0]]}}]}""";
            json = json.Replace("\"type\":\"vector\"", "\"type\":\"geojson\",\"lineMetrics\":true,\"data\":" + Data, StringComparison.Ordinal)
                .Replace(",\"source-layer\":\"roads\"", string.Empty, StringComparison.Ordinal);
            var prepared = GeoJsonLineStylePreparation.CreateWithRasterIcons(json, "osm", "line-pattern", "v1", new("line-pattern"), "synthetic", setup.Sprites, tilePolicy: new(ids, (int)(GeoJsonLinePreparation.WorldExtent / 32)));
            GeoJsonLineRegistration registration = prepared.Registration;
            MapStyle style = prepared.Style;
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("line-pattern", new GeoJsonLineSource(registration), [new GeoJsonLineResourceStage(registration)], memory, new Runtime());
            await using var map = new MapSession(manager, prepared.Tiles, style, new(), ids);
            map.SetViewport(new(512, 128));
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (map.PublishedTiles != 4)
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
                using var first = MapSpriteCatalogUse.AcquireUnqualified([owner]);
                byte[] pixels = await RenderAsync(device, replay.End(), null, dpi, spriteCatalogUse: first);
                Pixel(pixels, dpi, 200, 60, missing ? (byte)0 : (byte)137, 0, 0);
                Pixel(pixels, dpi, 268, 60, missing ? (byte)0 : (byte)137, 0, 0);
                Pixel(pixels, dpi, 320, 60, missing ? (byte)0 : (byte)137, 0, 0);
                Pixel(pixels, dpi, 268, 90, 0, 0, 0);
                using var second = MapSpriteCatalogUse.AcquireUnqualified([owner]);
                Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi, spriteCatalogUse: second));
            }

            await map.DisposeAsync();
            Assert.Equal(0, map.PublishedTiles);
        }
    }
}
