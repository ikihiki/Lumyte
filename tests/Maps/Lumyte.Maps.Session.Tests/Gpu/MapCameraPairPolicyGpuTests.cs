using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Real camera source-edge and optional-member decisions through native Vulkan drawing.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Missing/blocked members and padded source edges follow strict camera booleans without changing source ownership.</summary>
    /// <returns>Complete literal/expression equivalence and expected ink pixels at three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task CameraPairPolicyPixelsAsync()
    {
        using var device = VulkanDevice.Create();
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

                        var canvas = new Canvas2D();
                        canvas.Begin();
                        map.Record(canvas);
                        byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi);
                        bool visible = profile == 4 ? zoom == 0 : zoom == 1;
                        int x = profile == 4 ? zoom == 0 ? 254 : 252 : profile == 2 ? 280 : 256;
                        Pixel(pixels, dpi, x, 64, visible && profile is 0 or 2 ? (byte)255 : (byte)0, 0, visible && profile is 1 or 3 or 4 ? (byte)255 : (byte)0);
                        if (profile is 2 or 3)
                        {
                            Pixel(pixels, dpi, profile == 2 ? 256 : 280, 64, 255, 255, 255);
                        }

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

    private sealed class PairPolicyStage(bool edge) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(edge ? 992 : 512, 512)], false)], []);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
