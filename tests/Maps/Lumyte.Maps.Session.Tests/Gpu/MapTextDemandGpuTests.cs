using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Owned shaped outline generation and automatic run binding reach actual native rendering.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Known true alpha-distance fields retain source layout anchors, point/line placement and external submission ownership.</summary>
    /// <returns>Twenty-four immediate/retained readbacks across camera size/rotation and three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task DemandDistanceTextAtlasPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("name", "AB")]);
        const string Transform = "[\"step\",[\"zoom\"],\"uppercase\",1,\"lowercase\"]";
        string layer = "{\"type\":\"symbol\",\"layout\":{\"text-field\":\"{name}\",\"text-transform\":" + Transform + "}}";
        var demand = MapLibreTextDemand.CollectLayer(layer, [feature], [0, 1], applyLayerEligibility: true);
        Assert.Equal(new[] { "AB", "ab" }, demand.Texts);
        int shapeCalls = 0;
        TextLayout2D Shape(string text, IReadOnlyList<string> fonts, float size, MapLibreTextLayoutOptions options, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            shapeCalls++;
            Assert.Contains(text, new[] { "AB", "ab" });
            return RectangleLayout(text, 2);
        }

        MapLibreTextCatalog outlines = demand.PrepareCatalog(["Own Font"], Shape);
        Assert.Equal(2, shapeCalls);
        var atlas = MapLibreTextDistanceAtlas.Prepare(outlines, new(128, 64));
        await using MapSpriteAtlasOwner owner = await UploadOwnedDistanceAtlasAsync(device, atlas);
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (bool line in new[] { false, true })
            {
                foreach (int zoom in new[] { 0, 1 })
                {
                    using MapSpriteAtlasUse use = owner.BeginUse();
                    MapLibreTextCatalog catalog = atlas.Bind(use.Sprites);
                    string selected = zoom == 0 ? "AB" : "ab";
                    Assert.Equal(outlines.Layouts[selected].Bounds, catalog.Layouts[selected].Bounds);
                    string rotation = line ? "0" : "[\"step\",[\"zoom\"],0,1,90]";
                    string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"text-field\":\"{name}\",\"text-font\":[\"Own Font\"],\"text-size\":[\"step\",[\"zoom\"],16,1,32],\"text-rotate\":" + rotation + ",\"symbol-placement\":\"" + (line ? "line-center" : "point") + "\"},\"paint\":{\"text-color\":\"#00ff00\",\"text-opacity\":0.5,\"text-halo-color\":\"blue\",\"text-halo-width\":1,\"text-halo-blur\":0.5}}]}";
                    json = json.Replace("\"text-field\":\"{name}\"", "\"text-field\":\"{name}\",\"text-transform\":" + Transform, StringComparison.Ordinal);
                    MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", null, new Dictionary<string, MapLibreTextCatalog> { ["labels"] = catalog });
                    var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("own-distance-text-gpu", new Source(), [new GlyphTextStage(line)], memory, new Runtime());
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
                    Assert.Equal(2, shapeCalls);
                    DrawList2D recorded = canvas.End();
                    var replay = new Canvas2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(recorded);
                    byte[] pixels = await RenderAsync(device, replay.End(), null, dpi, spriteUse: use);
                    bool rotated = !line && zoom == 1;
                    Pixel(pixels, dpi, rotated ? 256 : zoom == 0 ? 244 : 232, rotated ? 40 : 64, 0, 188, 137);
                    Pixel(pixels, dpi, rotated ? 256 : zoom == 0 ? 268 : 280, rotated ? 88 : 64, 0, 188, 137);
                    Pixel(pixels, dpi, 220, 10, 0, 0, 0);
                    using MapSpriteAtlasUse retainedUse = owner.BeginUse();
                    using var scene = new DrawingScene2D();
                    DrawingNodeId2D node = scene.Insert(scene.Root, 0, recorded);
                    scene.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                    using DrawingSceneReadLease2D borrow = scene.Borrow();
                    Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi, spriteUse: retainedUse));
                }
            }
        }
    }
}
