using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual native hard/integrated path masks preserve paint filtering, holes and retained state.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Camera-selected polygon coverage changes fractional edge pixels for solid and prepared image fills.</summary>
    /// <returns>Whole replay/retained equivalence, binary hard edges, soft fractions and completed image ownership.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task FillAntialiasPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await using MapSpriteAtlasOwner color = await PrepareMixedAtlasAsync(device, false);
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (bool pattern in new[] { false, true })
            {
                foreach (int zoom in new[] { 0, 1 })
                {
                    using var use = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["color"] = color });
                    string paint = pattern ? "\"fill-pattern\":\"color:icon\"," : "\"fill-color\":[\"case\",[\"has\",\"name\"],\"#00ff00\",\"red\"],";
                    string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"fill\",\"type\":\"fill\",\"source\":\"osm\",\"source-layer\":\"land\",\"paint\":{" + paint + "\"fill-opacity\":0.5,\"fill-antialias\":[\"step\",[\"zoom\"],true,1,false]}}]}";
                    MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites);
                    var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("fill-antialias-gpu", new Source(), [new AntialiasStage()], memory, new Runtime());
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
                    DrawList2D recorded = canvas.End();
                    var replay = new Canvas2D();
                    replay.Begin();
                    replay.Translate(new(0.25f, 0));
                    replay.Replay(recorded);
                    byte[] pixels = await RenderAsync(device, replay.End(), null, dpi, spriteCatalogUse: use);
                    int partial = 0;
                    int width = (int)(512 * dpi);
                    int full = pattern ? 137 : 188;
                    for (int y = (int)(40 * dpi); y < (int)(128 * dpi); y++)
                    {
                        for (int x = (int)(150 * dpi); x < (int)(250 * dpi); x++)
                        {
                            byte value = pixels[(((y * width) + x) * 4) + (pattern ? 0 : 1)];
                            partial += value > 0 && value < full - 2 ? 1 : 0;
                        }
                    }

                    Assert.Equal(zoom == 0, partial > 0);
                    int insideX = zoom == 0 ? 180 : 104;
                    int insideY = zoom == 0 ? 60 : 56;
                    Pixel(pixels, dpi, insideX, insideY, pattern ? (byte)137 : (byte)0, pattern ? (byte)0 : (byte)188, 0);
                    Pixel(pixels, dpi, zoom == 0 ? 195 : 134, zoom == 0 ? 75 : 86, 0, 0, 0);
                    Pixel(pixels, dpi, 280, 60, 0, 0, 0);
                    using var retainedUse = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["color"] = color });
                    using var scene = new DrawingScene2D();
                    DrawingNodeId2D node = scene.Insert(scene.Root, 0, recorded);
                    scene.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                    using DrawingSceneReadLease2D borrow = scene.Borrow();
                    Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi, spriteCatalogUse: retainedUse));
                }
            }
        }
    }

    private sealed class AntialiasStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, MapGeometryType.Polygon, [new([new(320, 480), new(481, 480), new(320, 641)], false), new([new(380, 524), new(380, 544), new(400, 544), new(400, 524)], true)], [new("name", "Land")]);
            return ValueTask.FromResult(new MapTileContent([new("land", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
