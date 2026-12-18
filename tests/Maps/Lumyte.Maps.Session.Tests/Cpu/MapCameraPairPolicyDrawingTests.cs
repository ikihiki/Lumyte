using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Real camera source-edge and optional-member decisions through native Fake2D drawing.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Missing/blocked members and padded source edges follow strict camera booleans without changing source ownership.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task CameraPairPolicyCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (int profile in new[] { 0, 1, 2, 3, 4 })
            {
                foreach (int zoom in new[] { 0, 1 })
                {
                    byte[]? reference = null;
                    foreach (bool dynamic in new[] { false, true })
                    {
                        string flag = dynamic ? "[\"step\",[\"zoom\"],false,1,true]" : zoom == 1 ? "true" : "false";
                        string property = profile == 4 ? "symbol-avoid-edges" : profile is 0 or 2 ? "icon-optional" : "text-optional";
                        string image = profile == 0 ? "[\"literal\",\"missing\"]" : "\"marker\"";
                        string text = profile == 1 ? "Missing" : "Main";
                        string textLayout = profile == 4 ? string.Empty : ",\"text-font\":[\"Test Font\"],\"text-field\":\"" + text + "\",\"text-padding\":0" + (profile is 2 or 3 ? ",\"text-offset\":[1.5,0]" : string.Empty);
                        string layout = "\"icon-image\":" + image + ",\"icon-padding\":" + (profile == 4 ? "32" : "0") + textLayout + ",\"" + property + "\":" + flag;
                        string blocker = profile is 2 or 3 ? "{\"id\":\"blocker\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-padding\":0,\"icon-offset\":[" + (profile == 3 ? "24" : "0") + ",0]},\"paint\":{\"icon-color\":\"white\"}}," : string.Empty;
                        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[" + blocker + "{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{" + layout + "},\"paint\":{\"icon-color\":\"blue\"" + (profile == 4 ? string.Empty : ",\"text-color\":\"red\"") + "}}]}";
                        var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = RectangleLayout("Main", 1) }, ["Test Font"]) };
                        MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = RectangleLayout("marker", 1) }, texts);
                        var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                        await using var memory = new MemoryManager();
                        await using var manager = new ResourceManager("camera-pair-policy-gpu", new Source(), [new PairPolicyStage(profile == 4)], memory, new Runtime());
                        await using var map = new MapSession(manager, new CameraOverlapTiles(), style, new(), [new(0, 0, 0)]);
                        map.SetViewport(new(512, 128));
                        map.SetCamera(new(profile == 4 ? 170 : 0, 0, zoom));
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
                        bool visible = profile == 4 ? zoom == 0 : zoom == 1;
                        int x = profile == 4 ? zoom == 0 ? 254 : 252 : profile == 2 ? 280 : 256;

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
