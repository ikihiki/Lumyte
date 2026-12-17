using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual camera line layout changes using prepared outlines and bounded source geometry.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Camera controls match equivalent literal line styles through actual Vulkan rendering.</summary>
    /// <returns>Spacing, direction and bend readbacks at two zoom states and three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task CameraLinePolicyPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (int profile in new[] { 0, 1, 2 })
            {
                foreach (int zoom in new[] { 0, 1 })
                {
                    string property = profile == 0 ? "symbol-spacing" : profile == 1 ? "text-keep-upright" : "text-max-angle";
                    string low = profile == 0 ? "64" : profile == 1 ? "true" : "0";
                    string high = profile == 0 ? "512" : profile == 1 ? "false" : "180";
                    byte[]? reference = null;
                    foreach (bool dynamic in new[] { false, true })
                    {
                        string value = dynamic ? "[\"step\",[\"zoom\"]," + low + ",1," + high + "]" : zoom == 0 ? low : high;
                        string layout = "{\"text-font\":[\"Test Font\"],\"text-field\":\"Main\",\"text-allow-overlap\":true,\"symbol-placement\":\"" + (profile == 0 ? "line" : "line-center") + "\",\"" + property + "\":" + value + "}";
                        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":" + layout + ",\"paint\":{\"text-color\":\"#00ff00\",\"text-opacity\":0.5}}]}";
                        var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = RectangleLayout("Main", 2) }, ["Test Font"]) };
                        MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", null, texts);
                        var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                        await using var memory = new MemoryManager();
                        await using var manager = new ResourceManager("line-policy-gpu", new Source(), [new LinePolicyStage(profile)], memory, new Runtime());
                        await using var map = new MapSession(manager, new CameraOverlapTiles(), style, new(), [new(0, 0, 0)]);
                        map.SetViewport(new(512, 256));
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
                        if (reference is null)
                        {
                            reference = pixels;
                            bool green = false;
                            for (int index = 1; index < pixels.Length; index += 4)
                            {
                                green |= pixels[index] > 100;
                            }

                            Assert.Equal(profile != 2 || zoom != 0, green);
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

    private sealed class LinePolicyStage(int profile) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            MapPoint[] points = profile == 2 ? [new(256, 256), new(512, 512), new(768, 256)] : [new(768, 512), new(256, 512)];
            var feature = new MapTileFeature(1, MapGeometryType.LineString, [new(System.Collections.Immutable.ImmutableArray.CreateRange(points), false)], []);
            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
