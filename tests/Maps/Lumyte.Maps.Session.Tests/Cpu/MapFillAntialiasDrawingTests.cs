using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual native hard/integrated path masks preserve paint filtering, holes and retained state.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Camera-selected polygon coverage changes fractional edge contract for solid and prepared image fills.</summary>
    /// <returns>Fixed 2D command contracts without shader execution or pixel readback.</returns>
    [Fact]
    public async Task FillAntialiasCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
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

                    var canvas = new Fake2D();
                    canvas.Begin();
                    map.Record(canvas);
                    DrawList2D recorded = canvas.End();
                    var replay = new Fake2D();
                    replay.Begin();
                    replay.Translate(new(0.25f, 0));
                    replay.Replay(recorded);
                    byte[] contract = await RecordCommandsAsync(device, replay.End(), null, dpi, spriteCatalogUse: use);
                    Assert.NotEmpty(recorded.Commands.OfType<FillPathCommand2D>());
                    Assert.All(recorded.Commands.OfType<FillPathCommand2D>(), command => Assert.Equal(zoom == 0, command.State.PathAntialias));
                    using var retainedUse = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["color"] = color });
                    using var scene = new DrawingScene2D();
                    DrawingNodeId2D node = scene.Insert(scene.Root, 0, recorded);
                    scene.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                    using DrawingSceneReadLease2D borrow = scene.Borrow();
                    Assert.Equal(contract, await RecordCommandsAsync(device, null, borrow, dpi, spriteCatalogUse: retainedUse));
                }
            }
        }
    }
}
