using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual camera line layout changes using prepared outlines and bounded source geometry.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Camera controls match equivalent literal line styles through actual Vulkan rendering.</summary>
    /// <returns>Fixed 2D command contracts without shader execution or pixel readback.</returns>
    [Fact]
    public async Task CameraLinePolicyCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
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

                        var canvas = new Fake2D();
                        canvas.Begin();
                        map.Record(canvas);
                        byte[] contract = await RecordCommandsAsync(device, canvas.End(), null, dpi);
                        if (reference is null)
                        {
                            reference = contract;
                        }
                        else
                        {
                            Assert.Equal(reference, contract);
                        }
                    }
                }
            }
        }
    }
}
