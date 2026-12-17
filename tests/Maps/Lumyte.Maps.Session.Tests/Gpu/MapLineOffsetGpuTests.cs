using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual tangent and normal placement on horizontal, reversed and vertical source lines.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Feature/camera em offsets follow normalized glyph direction and retain scaled halo bounds.</summary>
    /// <returns>Literal/expression full-buffer equality plus fill/halo/exterior pixels.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task LineOffsetPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (int direction in new[] { 0, 1, 2 })
            {
                int zoom = direction == 0 ? 0 : 1;
                byte[]? reference = null;
                foreach (bool dynamic in new[] { false, true })
                {
                    string offset = dynamic ? "[\"case\",[\"has\",\"name\"],[\"interpolate\",[\"linear\"],[\"zoom\"],0,[\"literal\",[0.5,0.25]],1,[\"literal\",[1,0.5]]],[\"literal\",[0,0]]]" : zoom == 0 ? "[0.5,0.25]" : "[1,0.5]";
                    string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"text-font\":[\"Test Font\"],\"text-field\":\"Main\",\"text-size\":32,\"text-offset\":" + offset + ",\"symbol-placement\":\"line-center\",\"text-keep-upright\":false,\"text-allow-overlap\":true},\"paint\":{\"text-color\":\"red\",\"text-halo-color\":\"blue\",\"text-halo-width\":3,\"text-opacity\":0.5}}]}";
                    var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = RectangleLayout("Main", 2) }, ["Test Font"]) };
                    MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", null, texts);
                    var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("line-offset-gpu", new Source(), [new LineOffsetStage(direction)], memory, new Runtime());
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
                    int x = direction == 2 ? 240 : 248;
                    int y = direction == 1 ? 48 : 72;
                    Pixel(pixels, dpi, x, y, 188, 0, 0);
                    Pixel(pixels, dpi, direction == 2 ? x - 12 : x, direction == 2 ? y : y - 12, 0, 0, 188);
                    Pixel(pixels, dpi, direction == 2 ? x - 16 : x, direction == 2 ? y : y - 16, 0, 0, 0);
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

    private sealed class LineOffsetStage(int direction) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            MapPoint[] points = direction switch
            {
                1 => [new(768, 512), new(256, 512)],
                2 => [new(512, 256), new(512, 768)],
                _ => [new(256, 512), new(768, 512)],
            };
            var feature = new MapTileFeature(1, MapGeometryType.LineString, [new(System.Collections.Immutable.ImmutableArray.CreateRange(points), false)], [new("name", "Main")]);
            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
