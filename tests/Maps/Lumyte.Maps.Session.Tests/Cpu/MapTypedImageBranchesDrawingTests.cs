using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared image availability and continuous legacy alpha reach recorded fill, line and background paint.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Fractional zoom cannot switch image names before integer zoom, while opacity continues interpolating.</summary>
    /// <returns>Fixed 2D command snapshots and ordinary Session ownership checks without a GPU.</returns>
    [Fact]
    public async Task TypedAvailablePatternCameraCommandsAsync()
    {
        using var device = new CpuGraphicsDevice();
        byte[] row = [255, 0, 0, 128, 255, 0, 0, 128, 0, 0, 255, 128, 0, 0, 255, 128];
        byte[] rgba = [.. row, .. row];
        var manifest = MapLibreSpriteManifest.Parse("{\"Road\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2},\"Other\":{\"x\":2,\"y\":0,\"width\":2,\"height\":2}}", 4, 2);
        await using MapSpriteUpload upload = await MapSpriteUpload.StartAsync(device, manifest, rgba, rgba.Length + manifest.EstimatedMetadataBytes, 1048576);
        await using MapSpriteAtlasOwner owner = await upload.CompleteAsync();
        using var setup = MapSpriteCatalogUse.AcquireUnqualified([owner]);
        foreach (string type in new[] { "background", "fill", "line" })
        {
            string source = type == "background" ? string.Empty : ",\"source\":\"osm\",\"source-layer\":\"" + (type == "fill" ? "parks" : "roads") + "\"";
            string filter = type == "line" ? ",\"filter\":[\"==\",\"kind\",\"straight\"]" : string.Empty;
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pattern\",\"type\":\"" + type + "\"" + source + filter + ",\"paint\":{\"" + type + "-pattern\":[\"coalesce\",[\"case\",[\">\",[\"zoom\"],1.25],[\"image\",\"Other\"],\"missing\"],[\"image\",\"Road\"]],\"" + type + "-opacity\":{\"stops\":[[0,0.25],[2,0.75]]}" + (type == "line" ? ",\"line-width\":8" : string.Empty) + "}}]}";
            MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", setup.Sprites);
            var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("pattern-policy", new Source(), [new CartographicStage()], memory, new Runtime());
            await using var map = new MapSession(manager, new PatternPolicyTiles(), style, new(), [new(0, 0, 0)]);
            map.SetViewport(new(512, 128));
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (map.PublishedTiles != 1)
            {
                map.Advance();
                await Task.Delay(1, deadline.Token);
            }

            foreach (double zoom in new[] { 1.5, 2 })
            {
                map.SetCamera(new(0, 0, zoom));
                Assert.Equal(zoom, map.Camera.Zoom);
                var canvas = new Fake2D();
                canvas.Begin();
                map.Record(canvas);
                DrawList2D draw = canvas.End();
                using var retained = new DrawingScene2D();
                DrawingNodeId2D node = retained.Insert(retained.Root, 0, draw);
                retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                using DrawingSceneReadLease2D borrow = retained.Borrow();
                double alpha = (128d / 255) * (0.25 + (zoom / 4));
                byte ink = (byte)Math.Round(255 * ((1.055 * Math.Pow(alpha, 1 / 2.4)) - 0.055));
                foreach (float dpi in new[] { 1f, 1.5f, 2f })
                {
                    var replay = new Fake2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(draw);
                    using var directUse = MapSpriteCatalogUse.AcquireUnqualified([owner]);
                    byte[] contract = await RecordCommandsAsync(device, replay.End(), null, dpi, spriteCatalogUse: directUse);

                    using var retainedUse = MapSpriteCatalogUse.AcquireUnqualified([owner]);
                    Assert.Equal(contract, await RecordCommandsAsync(device, null, borrow, dpi, spriteCatalogUse: retainedUse));
                }
            }

            await map.DisposeAsync();
            Assert.Equal(0, map.PublishedTiles);
        }
    }
}
