using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual adaptive round-join geometry through imported MapLibre styles.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Only eligible round joins become sharp, independent of the ordinary miter limit.</summary>
    /// <returns>Software-Vulkan readback of join, straight segments and outside pixels.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task RoundLimitPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (float limit in new[] { 0f, 1.05f, 2f })
            {
                string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"round\",\"type\":\"line\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"line-join\":\"round\",\"line-miter-limit\":1,\"line-round-limit\":[\"case\",[\"has\",\"name\"]," + limit.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",0]},\"paint\":{\"line-width\":32,\"line-color\":\"#00ff00\",\"line-opacity\":0.5}}]}";
                MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm");
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("round-limit-gpu", new Source(), [new RoundLimitStage()], memory, new Runtime());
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
                byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi);
                Pixel(pixels, dpi, 269, 19, 0, limit == 2 ? (byte)188 : (byte)0, 0);
                Pixel(pixels, dpi, 200, 32, 0, 188, 0);
                Pixel(pixels, dpi, 256, 64, 0, 188, 0);
                Pixel(pixels, dpi, 274, 14, 0, 0, 0);
            }
        }
    }

    private sealed class RoundLimitStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(384, 448), new(512, 448), new(512, 576)], false)], [new("name", "Round")]);
            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
