using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual directional and camera collision policy effects without changing symbol ink.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Directional icon, numeric text and paired policies match literal padding at actual camera states.</summary>
    /// <returns>Pixel transitions and full-buffer equivalence at three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task CollisionPaddingPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (int profile in new[] { 0, 1, 2, 3 })
            {
                foreach (int zoom in new[] { 0, 1 })
                {
                    byte[]? reference = null;
                    foreach (bool dynamic in new[] { false, true })
                    {
                        bool text = profile == 2;
                        string prefix = text ? "text" : "icon";
                        string high = profile == 1 ? "[0,0,0,80]" : "[0,80,0,0]";
                        string active = zoom == 0 ? "0" : text ? "80" : "[\"literal\"," + high + "]";
                        string padding = dynamic ? text ? "[\"interpolate\",[\"linear\"],[\"zoom\"],0,0,1,80]" : "[\"step\",[\"zoom\"],0,1,[\"literal\"," + high + "]]" : active;
                        if (!text)
                        {
                            padding = "[\"case\",[\"==\",[\"id\"],1]," + padding + ",0]";
                        }

                        string field = text ? "\"text-field\":\"Main\",\"text-font\":[\"Test Font\"]" : "\"icon-image\":\"marker\"";
                        if (profile == 3)
                        {
                            field += ",\"text-field\":\"Main\",\"text-font\":[\"Test Font\"],\"text-padding\":0";
                        }

                        const string Color = "[\"case\",[\"==\",[\"id\"],1],\"red\",\"blue\"]";
                        string paint = "\"" + prefix + "-color\":" + Color + (profile == 3 ? ",\"text-color\":" + Color : string.Empty);
                        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{" + field + ",\"" + prefix + "-padding\":" + padding + "},\"paint\":{" + paint + "}}]}";
                        var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = RectangleLayout("Main", 1) }, ["Test Font"]) };
                        MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = RectangleLayout("marker", 1) }, texts);
                        var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                        await using var memory = new MemoryManager();
                        await using var manager = new ResourceManager("collision-padding-gpu", new Source(), [new PaddingStage()], memory, new Runtime());
                        await using var map = new MapSession(manager, new CameraOverlapTiles(), style, new(), [new(0, 0, 0)]);
                        map.SetViewport(new(512, 128));
                        map.SetCamera(new(0, 0, zoom));
                        Assert.Equal(zoom, map.Camera.Zoom);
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
                        Pixel(pixels, dpi, 256, 64, 255, 0, 0);
                        Pixel(pixels, dpi, zoom == 0 ? 288 : 320, 64, 0, 0, zoom == 0 || profile == 1 ? (byte)255 : (byte)0);
                        Pixel(pixels, dpi, 230, 64, 0, 0, 0);
                        if (reference is null)
                        {
                            reference = pixels;
                        }
                        else
                        {
                            Assert.Equal(reference, pixels);
                        }
                    }
                }
            }
        }
    }

    private sealed class PaddingStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var first = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
            var second = new MapTileFeature(2, MapGeometryType.Point, [new([new(576, 512)], false)], []);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [first, second])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
