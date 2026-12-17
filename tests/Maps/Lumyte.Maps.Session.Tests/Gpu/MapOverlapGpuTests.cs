using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual symbol collision policies with directed cooperative overlap.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Incoming camera policies check the prior symbol's stored mode rather than a single overlap flag.</summary>
    /// <returns>Real red/blue source-over pixels for the complete directed policy matrix.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task CooperativeOverlapPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (string prior in new[] { "never", "always", "cooperative" })
            {
                foreach (string incoming in new[] { "never", "always", "cooperative" })
                {
                    string Layer(string id, string mode, string color, float opacity, bool expression) => "{\"id\":\"" + id + "\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-overlap\":" + (expression ? "[\"step\",[\"zoom\"],\"" + mode + "\",2,\"never\"]" : "\"" + mode + "\"") + "},\"paint\":{\"icon-color\":\"" + color + "\",\"icon-opacity\":" + opacity.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}";
                    string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[" + Layer("first", prior, "red", 1, false) + "," + Layer("second", incoming, "blue", 0.5f, true) + "]}";
                    MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = RectangleLayout("marker", 1) });
                    var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("symbol-overlap-gpu", new Source(), [new OverlapStage()], memory, new Runtime());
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
                    bool visible = incoming == "always" || (incoming == "cooperative" && prior != "never");
                    Pixel(pixels, dpi, 256, 64, visible ? (byte)188 : (byte)255, 0, visible ? (byte)188 : (byte)0);
                    Pixel(pixels, dpi, 230, 64, 0, 0, 0);
                }
            }
        }
    }

    /// <summary>Camera booleans affect actual incoming drawing and subsequent blocking independently.</summary>
    /// <returns>Allow-overlap and ignore-placement pixel transitions at three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task CameraPlacementFlagsPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (bool ignore in new[] { false, true })
            {
                foreach (int zoom in new[] { 0, 1 })
                {
                    const string Flag = "[\"step\",[\"zoom\"],false,1,true]";
                    string Layer(string id, string color, float opacity, string? property) => "{\"id\":\"" + id + "\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\"" + (property is null ? string.Empty : ",\"" + property + "\":" + Flag) + "},\"paint\":{\"icon-color\":\"" + color + "\",\"icon-opacity\":" + opacity.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}";
                    string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[" + Layer("first", "red", 1, ignore ? "icon-ignore-placement" : null) + "," + Layer("second", "blue", 0.5f, ignore ? null : "icon-allow-overlap") + "]}";
                    MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = RectangleLayout("marker", 1) });
                    var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("camera-placement-gpu", new Source(), [new OverlapStage()], memory, new Runtime());
                    await using var map = new MapSession(manager, new CameraOverlapTiles(), style, new(), [new(0, 0, 0)]);
                    map.SetViewport(new(512, 128));
                    map.SetCamera(new(0, 0, zoom));
                    Assert.Equal((double)zoom, map.Camera.Zoom);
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
                    Pixel(pixels, dpi, 256, 64, zoom == 1 ? (byte)188 : (byte)255, 0, zoom == 1 ? (byte)188 : (byte)0);
                    Pixel(pixels, dpi, 230, 64, 0, 0, 0);
                }
            }
        }
    }

    private sealed class CameraOverlapTiles() : MapTileSet("cartographic-gpu", "v1", "cartographic-gpu", 0, 1, "bounded camera policy fixture", new("cartographic-gpu"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new("cartographic-gpu/tile");
    }

    private sealed class OverlapStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
