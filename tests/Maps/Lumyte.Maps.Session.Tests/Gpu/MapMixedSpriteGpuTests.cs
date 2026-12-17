using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Distinct color/signed-distance views share one pinned prepared namespace catalog.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Color pixels stay untinted, selected fields use tint, and color patterns ignore unselected fields.</summary>
    /// <returns>Actual two-owner submission-retired readbacks at three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task MixedSpriteCatalogPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await using MapSpriteAtlasOwner color = await PrepareMixedAtlasAsync(device, false);
        await using MapSpriteAtlasOwner field = await PrepareMixedAtlasAsync(device, true);
        Assert.Throws<ArgumentException>(() => MapSpriteCatalogUse.AcquireUnqualified([color, color]));
        Assert.Throws<InvalidOperationException>(() => MapSpriteCatalogUse.AcquireUnqualified([color, field], maxEntries: 1));
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (int profile in new[] { 0, 1, 2, 3 })
            {
                using var use = MapSpriteCatalogUse.AcquireUnqualified([color, field]);
                bool pattern = profile == 1;
                string json = pattern
                    ? "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pattern\",\"type\":\"background\",\"paint\":{\"background-pattern\":\"icon\",\"background-opacity\":0.5}}]}"
                    : "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"mixed\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":[\"get\",\"kind\"],\"icon-size\":4},\"paint\":{\"icon-color\":\"#00ff00\",\"icon-opacity\":0.5}}]}";
                if (profile >= 2)
                {
                    json = json.Replace("\"icon-opacity\":0.5", "\"icon-opacity\":0.5,\"icon-halo-color\":\"blue\",\"icon-halo-width\":4" + (profile == 3 ? ",\"icon-halo-blur\":2" : string.Empty), StringComparison.Ordinal);
                }

                MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites);
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("mixed-atlas-gpu", new Source(), [new MixedSpriteStage()], memory, new Runtime());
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
                Pixel(pixels, dpi, 200, 64, 137, 0, 0);
                Pixel(pixels, dpi, 320, 64, pattern ? (byte)137 : (byte)0, pattern ? (byte)0 : (byte)188, profile >= 2 ? (byte)137 : (byte)0);
                Pixel(pixels, dpi, 180, 64, pattern ? (byte)137 : (byte)0, 0, 0);
                Pixel(pixels, dpi, 350, 64, pattern ? (byte)137 : (byte)0, 0, 0);
                Pixel(pixels, dpi, 308, 64, pattern ? (byte)137 : (byte)0, 0, profile >= 2 ? (byte)188 : (byte)0);
            }
        }
    }

    private static async Task<MapSpriteAtlasOwner> PrepareMixedAtlasAsync(VulkanDevice device, bool sdf)
    {
        const int Width = 12;
        const int Height = 10;
        var manifest = MapLibreSpriteManifest.Parse("{\"icon\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2},\"mask\":{\"x\":2,\"y\":0,\"width\":10,\"height\":10,\"sdf\":true}}", Width, Height);
        byte[] pixels = new byte[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int offset = ((y * Width) + x) * 4;
                if (x >= 2)
                {
                    double position = x - 2;
                    double distance = Math.Min(Math.Min(position + 0.5 - 2.5, 7.5 - (position + 0.5)), Math.Min(y + 0.5 - 2.5, 7.5 - (y + 0.5)));
                    pixels[offset + 3] = (byte)Math.Clamp(Math.Round((0.75 + (distance / 8)) * 255), 0, 255);
                }
                else if (y < 2)
                {
                    pixels[offset] = 255;
                    pixels[offset + 3] = 128;
                }
            }
        }

        using var source = MapLibreSpritePixels.Prepare(manifest, pixels, 1048576);
        using MapLibreSpritePixels cropped = source.CropFormat(sdf, 1048576);
        MapLibreSpriteManifest selected = cropped.Manifest;
        Assert.Equal(sdf ? 10 : 2, selected.Width);
        Assert.Equal(sdf ? 10 : 2, selected.Height);
        byte[] compact = new byte[checked((int)selected.RequiredRgbaBytes)];
        cropped.CopyAtlasTo(compact);
        source.Dispose();
        await using MapSpriteUpload upload = await MapSpriteUpload.StartAsync(device, selected, compact, compact.Length + selected.EstimatedMetadataBytes, 1048576, sdf ? new(8, 0.75f, 2) : null);
        return await upload.CompleteAsync();
    }

    private sealed class MixedSpriteStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var bitmap = new MapTileFeature(1, MapGeometryType.Point, [new([new(400, 512)], false)], [new("kind", "icon")]);
            var field = new MapTileFeature(2, MapGeometryType.Point, [new([new(640, 512)], false)], [new("kind", "mask")]);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [bitmap, field])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
