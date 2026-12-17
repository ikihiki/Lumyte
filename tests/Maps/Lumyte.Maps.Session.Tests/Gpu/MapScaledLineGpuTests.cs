using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual scaled prepared line text and constant-screen-width vector halos.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Feature and camera scale preserve sampled glyph centers and logical halo width.</summary>
    /// <returns>Real Vulkan fill/halo/exterior pixels and equivalent literal rendering.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task ScaledLineTextPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (bool feature in new[] { false, true })
            {
                foreach (int zoom in new[] { 0, 1 })
                {
                    int size = zoom == 0 ? 8 : 32;
                    float scale = size / 16f;
                    byte[]? reference = null;
                    foreach (bool dynamic in new[] { false, true })
                    {
                        string selected = dynamic ? feature ? "[\"case\",[\"has\",\"name\"]," + size + ",16]" : "[\"step\",[\"zoom\"],8,1,32]" : size.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        string halo = dynamic ? "[\"case\",[\"has\",\"name\"],3,1]" : "3";
                        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"text-font\":[\"Test Font\"],\"text-field\":\"Main\",\"text-size\":" + selected + ",\"symbol-placement\":\"line-center\",\"text-allow-overlap\":true},\"paint\":{\"text-color\":\"red\",\"text-halo-color\":\"blue\",\"text-halo-width\":" + halo + ",\"text-opacity\":0.5}}]}";
                        var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = RectangleLayout("Main", 2) }, ["Test Font"]) };
                        MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", null, texts);
                        var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                        await using var memory = new MemoryManager();
                        await using var manager = new ResourceManager("scaled-line-gpu", new Source(), [new ScaledLineStage()], memory, new Runtime());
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
                        int x = (int)(256 - (12 * scale));
                        Pixel(pixels, dpi, x, 64, 188, 0, scale < 1 ? (byte)137 : (byte)0);
                        Pixel(pixels, dpi, x, (int)Math.Floor(64 - (5 * scale) - 2), 0, 0, 188);
                        Pixel(pixels, dpi, x, (int)Math.Floor(64 - (5 * scale) - 5), 0, 0, 0);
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

    private sealed class ScaledLineStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(256, 512), new(768, 512)], false)], [new("name", "Main")]);
            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
