using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared GeoJSON gradients connect source fractions to native paint and ordinary Session ownership.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Imported line-gradient reaches source metrics, dynamic opacity, translation and retained contract.</summary>
    /// <returns>Fixed 2D command contracts without shader execution or pixel readback.</returns>
    [Fact]
    public async Task TiledGeoJsonGradientCommandsAsync()
    {
        string json = """{"version":8,"sources":{"route":{"type":"geojson","lineMetrics":true,"attribution":"Inline synthetic source","data":{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road"},"geometry":{"type":"LineString","coordinates":[[-45,-10],[0,-10],[45,-10]]}}]}}},"layers":[{"id":"bg","type":"background","paint":{"background-color":"black"}},{"id":"road","type":"line","source":"route","filter":["==","name","Road"],"paint":{"line-width":["case",["has","name"],8,2],"line-color":"#00000000","line-gradient":["interpolate",["linear"],["line-progress"],0,"red",1,"blue"],"line-opacity":["case",["has","name"],0.5,1],"line-translate":[12,-4],"line-blur":1}}]}""";
        using var device = new CpuGraphicsDevice();

        foreach (bool tiled in new[] { false, true })
        {
            MapTileId[] ids = tiled ? [new(1, 0, 1), new(1, 1, 1)] : [new(0, 0, 0)];
            GeoJsonLineTilePolicy? policy = tiled ? new(ids, (int)(GeoJsonLinePreparation.WorldExtent / 32)) : null;
            var prepared = GeoJsonLineStylePreparation.Create(json, "route", "inline-native", "v1", new("inline-native"), "fallback", tilePolicy: policy);
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("inline-geo-style", new GeoJsonLineSource(prepared.Registration), [new GeoJsonLineResourceStage(prepared.Registration)], memory, new Runtime());
            MapTileSet tiles = tiled ? prepared.Tiles : new GradientWorldReferenceTiles(prepared.Registration);
            await using var map = new MapSession(manager, tiles, prepared.Style, new(), ids);
            map.SetCamera(new(0, 0, 1));
            map.SetViewport(new(512, 128));
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (map.PublishedTiles != ids.Length)
            {
                map.Advance();
                await Task.Delay(1, deadline.Token);
            }

            var canvas = new Fake2D();
            canvas.Begin();
            map.Record(canvas);
            DrawList2D draw = canvas.End();
            using var retained = new DrawingScene2D();
            DrawingNodeId2D node = retained.Insert(retained.Root, 0, draw);
            retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
            using DrawingSceneReadLease2D borrow = retained.Borrow();
            foreach (float dpi in new[] { 1f, 1.5f, 2f })
            {
                var replay = new Fake2D();
                replay.Begin();
                replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                replay.Replay(draw);
                byte[] contract = await RecordCommandsAsync(device, replay.End(), null, dpi);
                Assert.Equal(contract, await RecordCommandsAsync(device, null, borrow, dpi));
            }

            await map.DisposeAsync();
            Assert.Equal(0, map.PublishedTiles);
        }
    }
}
