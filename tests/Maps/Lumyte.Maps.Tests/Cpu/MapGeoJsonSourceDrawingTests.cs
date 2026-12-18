using System.Numerics;
using System.Text;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Maps.Mvt;
using Lumyte.Mathematics.Colors;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Explicit portable GeoJSON source-to-native pipeline, not automatic MapLibre source/style import.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Private registered input reaches a schema-bound Session and native/retained pixels at three DPI scales.</summary>
    /// <returns>Manager, revision admission and CPU command checks.</returns>
    [Fact]
    public async Task GeoJsonRegisteredSourceCommandsAsync()
    {
        byte[] input = Encoding.UTF8.GetBytes("""{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"name":"Road"},"geometry":{"type":"LineString","coordinates":[[-45,0],[0,0],[45,0]]}}]}""");
        var registration = new GeoJsonLineRegistration("native-geo", "v1", new("native-geo"), "roads", input, true);
        input.AsSpan().Clear();
        var tiles = new GeoJsonLineTileSet(registration, "synthetic GeoJSON source");
        var style = new MapStyle(GeoJsonLineRegistration.SchemaId, "v1", new(0, 0, 0, 1), [new("roads", new(0, 0, 1, 1), new StrokeStyle2D { Width = 8 })]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("native-geo-source", new GeoJsonLineSource(registration), [new GeoJsonLineResourceStage(registration)], memory, new Runtime());
        await using var map = new MapSession(manager, tiles, style, new(), [new(0, 0, 0)]);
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
        Assert.Equal(0, road.Style.EdgeSoftness);
        Assert.Equal(new SRgba<float>(0, 0, 1, 1f), Assert.IsType<SolidPaintNode2D>(road.Paint.Root).Color);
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
