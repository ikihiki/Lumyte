using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Composite source namespaces share borrowed color/SDF atlases through one consuming submission.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Source painter order, mixed sprite profiles and original-id fitted text survive composition.</summary>
    /// <returns>Real two-owner retirement with bitmap/field overlap and fitted pair pixels at three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task CompositePreparedSpritePixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await using MapSpriteAtlasOwner color = await PrepareMixedAtlasAsync(device, false);
        await using MapSpriteAtlasOwner field = await PrepareMixedAtlasAsync(device, true);
        var composition = new MapLibreSourceComposition(["a", "ab"]);
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (bool reverse in new[] { false, true })
            {
                using var use = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["color"] = color, ["sdf"] = field });
                const string Bitmap = "{\"id\":\"bitmap\",\"type\":\"symbol\",\"source\":\"a\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"color:icon\",\"icon-size\":16,\"icon-allow-overlap\":true}}";
                const string Field = "{\"id\":\"field\",\"type\":\"symbol\",\"source\":\"ab\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"sdf:mask\",\"icon-size\":4,\"icon-allow-overlap\":true},\"paint\":{\"icon-color\":\"#00ff00\",\"icon-opacity\":0.5}}";
                const string Pair = "{\"id\":\"combo\",\"type\":\"symbol\",\"source\":\"ab\",\"source-layer\":\"labels\",\"layout\":{\"icon-image\":\"color:icon\",\"icon-text-fit\":\"both\",\"icon-allow-overlap\":true,\"text-font\":[\"Test Font\"],\"text-field\":\"T\",\"text-allow-overlap\":true},\"paint\":{\"text-color\":\"blue\",\"text-opacity\":0.5}}";
                string json = "{\"version\":8,\"sources\":{\"a\":{\"type\":\"vector\"},\"ab\":{\"type\":\"vector\"}},\"layers\":[" + (reverse ? Field + "," + Bitmap : Bitmap + "," + Field) + "," + Pair + "]}";
                var texts = new Dictionary<string, MapLibreTextCatalog> { ["combo"] = new(new Dictionary<string, TextLayout2D> { ["T"] = RectangleLayout("T", 1) }, ["Test Font"]) };
                MapStyle imported = composition.ParseStyleWithRasterIcons(json, "cartographic-gpu", "v1", use.Sprites, texts);
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("composite-sprite-gpu", new Source(), [new CompositeSpriteStage(composition)], memory, new Runtime());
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
                Pixel(pixels, dpi, 256, 64, reverse ? (byte)188 : (byte)137, reverse ? (byte)137 : (byte)188, 0);
                Pixel(pixels, dpi, 270, 64, 188, 0, 0);
                Pixel(pixels, dpi, 400, 64, 137, 0, 188);
                Pixel(pixels, dpi, 420, 64, 0, 0, 0);
                Pixel(pixels, dpi, 280, 64, 0, 0, 0);
            }
        }
    }

    private sealed class CompositeSpriteStage(MapLibreSourceComposition composition) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var center = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
            var pair = new MapTileFeature(2, MapGeometryType.Point, [new([new(800, 512)], false)], []);
            var a = new MapTileContent([new("poi", 1024, [center])], "v1", 65536, 65536);
            var b = new MapTileContent([new("poi", 1024, [center]), new("labels", 1024, [pair])], "v2", 65536, 65536);
            return ValueTask.FromResult(composition.ComposeTile(new Dictionary<string, MapTileContent> { ["a"] = a, ["ab"] = b }, 1024 * 1024, 1024 * 1024, cancellationToken));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
