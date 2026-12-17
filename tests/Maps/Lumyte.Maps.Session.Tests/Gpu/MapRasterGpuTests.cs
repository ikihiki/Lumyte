using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual sampled sprite region, alpha, density and point transform readback.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Uploaded atlas subregions render imported icons at both DPI scales and rotations without neighbor leakage.</summary>
    /// <returns>Completed Vulkan pixel checks; all borrowed resources remain alive until submission completion.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task RasterSpritePixelsAsync()
    {
        using var device = VulkanDevice.Create();
        byte[] row = [255, 0, 0, 255, 255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 128];
        byte[] rgba = [.. row, .. row];
        var manifest = MapLibreSpriteManifest.Parse("""{"icon":{"x":2,"y":0,"width":2,"height":2}}""", 4, 2);
        long sourceBytes = rgba.Length + manifest.EstimatedMetadataBytes;
        await Assert.ThrowsAsync<ArgumentException>(() => MapSpriteUpload.StartAsync(device, manifest, rgba.AsMemory(0, 4), sourceBytes, 1048576));
        await Assert.ThrowsAsync<ArgumentException>(() => MapSpriteUpload.StartAsync(device, manifest, rgba, 1, 1048576));
        await Assert.ThrowsAsync<ArgumentException>(() => MapSpriteUpload.StartAsync(device, manifest, rgba, sourceBytes, 1048576, new(8, 0.75f)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => MapSpriteUpload.StartAsync(device, manifest, rgba, sourceBytes, 1));
        await using MapSpriteUpload upload = await MapSpriteUpload.StartAsync(device, manifest, rgba, sourceBytes, 1048576);
        Array.Fill(rgba, (byte)0);
        await using MapSpriteAtlasOwner atlas = await upload.CompleteAsync();
        foreach (float opacity in new[] { 0f, 0.5f, 1f })
        {
            foreach (float dpi in new[] { 1f, 2f })
            {
                foreach (int rotation in new[] { 0, 90 })
                {
                    using var use = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["default"] = atlas, ["theme"] = atlas });
                    IReadOnlyDictionary<string, MapPreparedSprite> catalog = use.Sprites;
                    string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icon\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"theme:icon\",\"icon-size\":8,\"icon-rotate\":" + rotation + "}}]}";
                    json = json.Replace("\"icon-size\":8", "\"icon-size\":8,\"icon-pitch-alignment\":[\"step\",[\"zoom\"],\"map\",1,\"viewport\"]", StringComparison.Ordinal);
                    string alpha = opacity == 0.5f ? """["case",["has","name"],0.5,1]""" : opacity == 0 ? "0" : "1";
                    json = json.Replace("}}]}", "},\"paint\":{\"icon-opacity\":" + alpha + "}}]}", StringComparison.Ordinal);
                    MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", catalog);
                    var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("raster-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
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
                    byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi, spriteCatalogUse: use);
                    Pixel(pixels, dpi, rotation == 0 ? 252 : 256, rotation == 0 ? 64 : 60, 0, opacity == 0 ? (byte)0 : opacity == 1 ? (byte)255 : (byte)188, 0);
                    Pixel(pixels, dpi, rotation == 0 ? 260 : 256, rotation == 0 ? 64 : 68, 0, 0, opacity == 0 ? (byte)0 : opacity == 1 ? (byte)188 : (byte)137);
                    Pixel(pixels, dpi, 244, 64, 0, 0, 0);
                }
            }
        }

        foreach (float dpi in new[] { 1f, 2f })
        {
            foreach (bool pan in new[] { false, true })
            {
                using var use = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["default"] = atlas });
                const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"pattern","type":"background","paint":{"background-pattern":"icon","background-opacity":0.5}}]}""";
                MapStyle imported = MapLibreStyle.ParseWithRasterIcons(Json, "cartographic-gpu", "v1", "osm", use.Sprites);
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("pattern-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
                await using var map = new MapSession(manager, new CartographicTiles(), style, new(), [new(0, 0, 0)]);
                map.SetViewport(new(512, 128));
                map.SetCamera(new(pan ? 360.0 / 512 : 0, 0, 0));
                var canvas = new Canvas2D();
                canvas.Begin();
                map.Record(canvas);
                byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi, spriteCatalogUse: use);
                Pixel(pixels, dpi, 32, 32, 0, pan ? (byte)0 : (byte)188, pan ? (byte)137 : (byte)0);
                Pixel(pixels, dpi, 33, 32, 0, pan ? (byte)188 : (byte)0, pan ? (byte)0 : (byte)137);
                Pixel(pixels, dpi, 200, 100, 0, pan ? (byte)0 : (byte)188, pan ? (byte)137 : (byte)0);
            }
        }

        foreach (float dpi in new[] { 1f, 2f })
        {
            foreach (bool translate in new[] { false, true })
            {
                using var use = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["default"] = atlas });
                string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"pattern","type":"fill","source":"osm","source-layer":"parks","paint":{"fill-pattern":["case",["has","name"],"icon","absent"],"fill-opacity":["step",["zoom"],0.5,1,1],"fill-translate":[SHIFT,0]}}]}""".Replace("SHIFT", translate ? "1" : "0", StringComparison.Ordinal);
                MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites);
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("fill-pattern-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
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
                byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi, spriteCatalogUse: use);
                Pixel(pixels, dpi, 160, 32, 0, translate ? (byte)0 : (byte)188, translate ? (byte)137 : (byte)0);
                Pixel(pixels, dpi, 161, 32, 0, translate ? (byte)188 : (byte)0, translate ? (byte)0 : (byte)137);
                Pixel(pixels, dpi, 256, 64, 0, 0, 0);
                Pixel(pixels, dpi, 100, 32, 0, 0, 0);
            }
        }

        foreach ((float dpi, int scenario) in new[] { (1f, 0), (2f, 0), (1f, 1), (2f, 1), (1f, 2), (2f, 2) })
        {
            using var use = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["default"] = atlas });
            const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"fitted","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"icon","icon-text-fit":["step",["zoom"],"both",5,"none"],"icon-text-fit-padding":["interpolate",["linear"],["zoom"],0,["literal",[2,4,2,4]],4,["literal",[6,8,6,8]]],"text-font":["Test Font"],"text-field":"Point"},"paint":{"text-color":"white"}}]}""";
            var texts = new Dictionary<string, MapLibreTextCatalog> { ["fitted"] = new(new Dictionary<string, TextLayout2D> { ["Point"] = RectangleLayout("Point", 1) }, ["Test Font"]) };
            bool shifted = scenario != 0;
            bool retry = scenario == 2;
            string json = retry ? Json.Replace("\"text-field\":\"Point\"", "\"text-field\":\"Point\",\"text-variable-anchor-offset\":[\"center\",[0,0],\"top-left\",[0.75,0.25]]", StringComparison.Ordinal)
                : shifted ? Json.Replace("\"text-field\":\"Point\"", "\"text-field\":\"Point\",\"text-anchor\":\"top-left\",\"text-offset\":[0.5,0.25]", StringComparison.Ordinal) : Json;
            MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites, texts);
            MapStyleLayer[] layers = retry ? [MapStyleLayer.Symbols("poi", RectangleLayout("blocker", 1), collisionPadding: 0, scale: 0.1f), .. imported.Layers] : imported.Layers.ToArray();
            var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), layers);
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("icon-text-fit-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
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
            byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi, spriteCatalogUse: use);
            int dx = retry ? 22 : shifted ? 18 : 0;
            int dy = shifted ? 9 : 0;
            Pixel(pixels, dpi, 244 + dx, 64 + dy, 0, 255, 0);
            Pixel(pixels, dpi, 268 + dx, 64 + dy, 0, 0, 188);
            Pixel(pixels, dpi, 252 + dx, 58 + dy, 0, 255, 0);
            Pixel(pixels, dpi, 252 + dx, 64 + dy, 255, 255, 255);
            Pixel(pixels, dpi, 240 + dx, 64 + dy, 0, 0, 0);
            Pixel(pixels, dpi, 252 + dx, 55 + dy, 0, 0, 0);
            if (retry)
            {
                Pixel(pixels, dpi, 256, 64, 255, 255, 255);
                Pixel(pixels, dpi, 244, 64, 0, 0, 0);
            }
        }
    }
}
