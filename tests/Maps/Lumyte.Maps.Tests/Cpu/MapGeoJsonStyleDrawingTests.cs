using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps.Mvt;
using Lumyte.Mathematics.Colors;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Inline GeoJSON source declarations bind atomically to imported native paint and ordinary Session ownership.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Original GeoJSON style without source-layer reaches dynamic 2D paint, opacity and retained replay.</summary>
    /// <returns>CPU command checks and completed Session stop checks.</returns>
    [Fact]
    public async Task InlineGeoJsonStyleCommandsAsync()
    {
        string json = """{"version":8,"sources":{"route":{"type":"geojson","lineMetrics":true,"attribution":"Inline synthetic source","data":{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road"},"geometry":{"type":"LineString","coordinates":[[-45,0],[0,0],[45,0]]}}]}}},"layers":[{"id":"bg","type":"background","paint":{"background-color":"black"}},{"id":"road","type":"line","source":"route","filter":["==","name","Road"],"paint":{"line-width":["case",["has","name"],8,2],"line-color":["case",["has","name"],"blue","red"],"line-opacity":0.5,"line-blur":1}}]}""";
        var prepared = GeoJsonLineStylePreparation.Create(json, "route", "inline-native", "v1", new("inline-native"), "fallback");
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("inline-geo-style", new GeoJsonLineSource(prepared.Registration), [new GeoJsonLineResourceStage(prepared.Registration)], memory, new Runtime());
        await using var map = new MapSession(manager, prepared.Tiles, prepared.Style, new(), [new(0, 0, 0)]);
        map.SetViewport(new(512, 128));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PublishedTiles != 1)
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
        StrokePathCommand2D road = Assert.Single(draw.ObservedCommands().OfType<StrokePathCommand2D>());
        Assert.Equal(8, road.Style.Width);
        Assert.Equal(1, road.Style.EdgeSoftness);
        Assert.Equal(new SRgba<float>(0, 0, 1, 0.5f), Assert.IsType<SolidPaintNode2D>(road.Paint.Root).Color);
        Assert.Equal(3, road.Path.Segments.Count);
        Assert.Equal(PathVerb2D.Move, road.Path.Segments[0].Verb);
        Assert.All(road.Path.Segments.Skip(1), segment => Assert.Equal(PathVerb2D.Line, segment.Verb));
        Assert.Equal(road.Path.Segments[0].P0.Y, road.Path.Segments[2].P0.Y);
        Assert.True(road.Path.Segments[0].P0.X < road.Path.Segments[1].P0.X);
        Assert.True(road.Path.Segments[1].P0.X < road.Path.Segments[2].P0.X);
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            var replay = new Fake2D();
            replay.Begin();
            replay.Scale(new(dpi));
            replay.Translate(new(0.25f, 0));
            replay.Replay(draw);
            DrawList2D direct = replay.End();
            var retainedReplay = new Fake2D();
            retainedReplay.Begin();
            retainedReplay.Scale(new(dpi));
            foreach (Fake2D.SceneEntry entry in Fake2D.Inspect(borrow))
            {
                Assert.Empty(entry.Clips);
                retainedReplay.Save();
                retainedReplay.ConcatTransform(entry.Transform);
                retainedReplay.Replay(entry.Content);
                retainedReplay.Restore();
            }

            Assert.Equal(direct.ObservedCommands().Select(Fake2D.Describe), retainedReplay.End().ObservedCommands().Select(Fake2D.Describe));
        }

        await map.DisposeAsync();
        Assert.Equal(0, map.PublishedTiles);
    }
}
