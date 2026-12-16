using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Discrete image selection and continuous legacy alpha reach native fill, line and background paint.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Fractional zoom cannot switch image names before integer zoom, while opacity continues interpolating.</summary>
    /// <returns>Thirty-six readbacks covering three pattern types, zoom1.5/2 and DPI1/1.5/2 with retained equality.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task LegacyPatternCameraPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        byte[] row = [255, 0, 0, 128, 255, 0, 0, 128, 0, 0, 255, 128, 0, 0, 255, 128];
        byte[] rgba = [.. row, .. row];
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2},\"Other\":{\"x\":2,\"y\":0,\"width\":2,\"height\":2}}", 4, 2);
        await using MapSpriteUpload upload = await MapSpriteUpload.StartAsync(device, manifest, rgba, rgba.Length + manifest.EstimatedMetadataBytes, 1048576);
        await using MapSpriteAtlasOwner owner = await upload.CompleteAsync();
        using var setup = MapSpriteCatalogUse.AcquireUnqualified([owner]);
        foreach (string type in new[] { "background", "fill", "line" })
        {
            string source = type == "background" ? string.Empty : ",\"source\":\"osm\",\"source-layer\":\"" + (type == "fill" ? "parks" : "roads") + "\"";
            string filter = type == "line" ? ",\"filter\":[\"==\",\"kind\",\"straight\"]" : string.Empty;
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pattern\",\"type\":\"" + type + "\"" + source + filter + ",\"paint\":{\"" + type + "-pattern\":{\"stops\":[[0,\"Road\"],[1.25,\"Other\"]]},\"" + type + "-opacity\":{\"stops\":[[0,0.25],[2,0.75]]}" + (type == "line" ? ",\"line-width\":8" : string.Empty) + "}}]}";
            MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", setup.Sprites);
            var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("pattern-policy", new Source(), [new CartographicStage()], memory, new Runtime());
            await using var map = new MapSession(manager, new PatternPolicyTiles(), style, new(), [new(0, 0, 0)]);
            map.SetViewport(new(512, 128));
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (map.PublishedTiles != 1)
            {
                map.Advance();
                await Task.Delay(1, deadline.Token);
            }

            foreach (double zoom in new[] { 1.5, 2 })
            {
                map.SetCamera(new(0, 0, zoom));
                Assert.Equal(zoom, map.Camera.Zoom);
                var canvas = new Canvas2D();
                canvas.Begin();
                map.Record(canvas);
                DrawList2D draw = canvas.End();
                using var retained = new DrawingScene2D();
                DrawingNodeId2D node = retained.Insert(retained.Root, 0, draw);
                retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                using DrawingSceneReadLease2D borrow = retained.Borrow();
                double alpha = (128d / 255) * (0.25 + (zoom / 4));
                byte ink = (byte)Math.Round(255 * ((1.055 * Math.Pow(alpha, 1 / 2.4)) - 0.055));
                foreach (float dpi in new[] { 1f, 1.5f, 2f })
                {
                    var replay = new Canvas2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(draw);
                    using var directUse = MapSpriteCatalogUse.AcquireUnqualified([owner]);
                    byte[] pixels = await RenderAsync(device, replay.End(), null, dpi, spriteCatalogUse: directUse);
                    Pixel(pixels, dpi, type == "line" ? 256 : 64, type == "line" ? 64 : 8, zoom == 1.5 ? ink : (byte)0, 0, zoom == 2 ? ink : (byte)0);
                    if (type != "background")
                    {
                        Pixel(pixels, dpi, 256, type == "fill" ? 64 : 8, 0, 0, 0);
                    }

                    using var retainedUse = MapSpriteCatalogUse.AcquireUnqualified([owner]);
                    Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi, spriteCatalogUse: retainedUse));
                }
            }

            await map.DisposeAsync();
            Assert.Equal(0, map.PublishedTiles);
        }
    }

    private sealed class PatternPolicyTiles() : MapTileSet("cartographic-gpu", "v1", "cartographic-gpu", 0, 4, "bounded integer/fractional policy fixture", new("cartographic-gpu"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new("cartographic-gpu/tile");
    }
}
