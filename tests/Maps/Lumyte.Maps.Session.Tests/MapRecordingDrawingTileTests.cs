using System.Numerics;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks independent drawing preparation for adopted source tiles.</summary>
public sealed partial class MapRecordingTests
{
    /// <summary>Consecutive road passes use one path per feature and retain separate strokes.</summary>
    /// <returns>The tile recording assertions.</returns>
    [Fact]
    public async Task RoadCasingSharesOnlyTheMatchingFeatureGeometryAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        var first = new MapTileFeature(null, MapGeometryType.LineString, [new([new(80, 160), new(400, 320)], false)], []);
        var second = new MapTileFeature(null, MapGeometryType.LineString, [new([new(240, 320), new(560, 480)], false)], []);
        var tile = new MapTileContent([new("roads", 4096, [first, second])], "one", 0, 0);
        var style = new MapStyle("recording", "road-casing", new(0, 0, 0, 1), [
            new("roads", new(0, 0, 0, 1), new() { Width = 5 }),
            new("roads", new(1, 1, 1, 1), new() { Width = 3 }),
        ]);

        (DrawingScene2D scene, _) = await MapSession.PrepareDrawingTileAsync(new(8, 201, 112), tile, style, 8, 1, text);
        using (scene)
        {
            using DrawingSceneReadLease2D read = scene.Borrow();
            IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)read).Entries;
            Assert.Equal(3, entries.Count);
            StrokePathCommand2D[] casing = entries[1].Content.GetCommands<StrokePathCommand2D>(0, 2).ToArray();
            StrokePathCommand2D[] interior = entries[2].Content.GetCommands<StrokePathCommand2D>(0, 2).ToArray();
            Assert.Equal(new Vector2(10, 20), casing[0].Path.Segments[0].P0);
            Assert.Equal(new Vector2(30, 40), casing[1].Path.Segments[0].P0);
            Assert.Same(casing[0].Path, interior[0].Path);
            Assert.Same(casing[1].Path, interior[1].Path);
            Assert.Equal(5, casing[0].Style.Width);
            Assert.Equal(3, interior[0].Style.Width);
        }
    }

    /// <summary>Recycling scene scratch across layers and tiles keeps polygon rings and earlier command lists intact.</summary>
    /// <returns>The tile recording assertions.</returns>
    [Fact]
    public async Task ReusedScenePathBuilderKeepsTileSnapshotsIndependentAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device);
        System.Collections.Immutable.ImmutableArray<MapTilePath> rings = [
            new([new(80, 80), new(240, 80), new(240, 240), new(80, 240)], false),
            new([new(120, 120), new(120, 200), new(200, 200), new(200, 120)], true),
        ];
        var polygon = new MapTileFeature(null, MapGeometryType.Polygon, rings, []);
        var line = new MapTileFeature(null, MapGeometryType.LineString, [new([new(0, 512), new(512, 0)], false)], []);
        var tile = new MapTileContent([new("land", 4096, [polygon]), new("roads", 512, [line])], "one", 0, 0);
        var style = new MapStyle("recording", "independent-paths", new(0, 0, 0, 1), [
            new("land", new(0, 1, 0, 1)),
            new("roads", new(1, 1, 1, 1), new() { Width = 3 }),
        ]);

        (DrawingScene2D first, _) = await MapSession.PrepareDrawingTileAsync(new(8, 201, 112), tile, style, 8, 1, text);
        using (first)
        {
            (DrawingScene2D second, _) = await MapSession.PrepareDrawingTileAsync(new(8, 202, 112), tile, style, 9, 1, text);
            using (second)
            using (DrawingSceneReadLease2D read = first.Borrow())
            using (DrawingSceneReadLease2D other = second.Borrow())
            {
                IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)read).Entries;
                Path2D land = Assert.IsType<FillPathCommand2D>(Assert.Single(entries[1].Content.DirectCommands)).Path;
                Path2D road = Assert.IsType<StrokePathCommand2D>(Assert.Single(entries[2].Content.DirectCommands)).Path;
                DrawingSceneEntry2D scaledLayer = ((IDrawingSceneSource2D)other).Entries[1];
                Path2D scaled = Assert.IsType<FillPathCommand2D>(Assert.Single(scaledLayer.Content.DirectCommands)).Path;
                Assert.Equal(10, land.Segments.Count);
                Assert.Equal(new Vector2(10, 10), land.Segments[0].P0);
                Assert.Equal(PathVerb2D.Close, land.Segments[4].Verb);
                Assert.Equal(PathVerb2D.Move, land.Segments[5].Verb);
                Assert.Equal(new Vector2(15, 15), land.Segments[5].P0);
                Assert.Equal(PathVerb2D.Close, land.Segments[9].Verb);
                Assert.Equal(2, road.Segments.Count);
                Assert.Equal(new Vector2(512, 0), road.Segments[1].P0);
                Assert.Equal(new Vector2(20, 20), scaled.Segments[0].P0);
            }
        }
    }

    /// <summary>Prepared labels share a command without reordering vector labels or losing evicted packets.</summary>
    /// <param name="capacity">Maximum number of published runs.</param>
    /// <returns>The drawing checks after text resources have retired.</returns>
    [Theory]
    [InlineData(128)]
    [InlineData(1)]
    public async Task TileLabelBatchesRespectOrderAndPacketLifetimeAsync(int capacity)
    {
        using var device = new CpuGraphicsDevice();
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.Close();
        Path2D shape = path.Build();
        var red = new TextGeometry2D(shape, PaintGraph2D.Solid(new(1, 0, 0, 1)));
        var green = new TextGeometry2D(shape, PaintGraph2D.Solid(new(0, 1, 0, 1)));
        var blue = new TextGeometry2D(shape, PaintGraph2D.Solid(new(0, 0, 1, 1)));
        var bounds = new Rect2D(0, 0, 8, 8);
        var layouts = new Dictionary<string, TextLayout2D>
        {
            ["A"] = TextLayout2D.FromDrawings("A", bounds, bounds, 1, [red]),
            ["B"] = TextLayout2D.FromDrawings("B", bounds, bounds, 1, [green]),
            ["C"] = TextLayout2D.FromDrawings("C", bounds, bounds, 1, [blue]),
            ["AB"] = TextLayout2D.FromDrawings("AB", bounds, bounds, 1, [red, green]),
        };

        static MapTileFeature Label(string name, int x) => new(null, MapGeometryType.Point, [new([new(x, 2048)], false)], [new("name", name)]);
        var style = new MapStyle("recording", "mixed", new(0, 0, 0, 1), [MapStyleLayer.Labels("poi", new(layouts))]);
        var tile = new MapTileContent([new("poi", 4096, [Label("A", 512), Label("B", 1024), Label("AB", 1536), Label("C", 2048), Label("A", 2560)])], "mixed", 0, 0);

        DrawingScene2D scene;
        int count;
        await using (var text = new TextDrawingContext2D(device, new() { MaxRecordings = capacity, PacketCacheThreshold = 1 }))
        {
            (scene, count) = await MapSession.PrepareDrawingTileAsync(new(8, 201, 112), tile, style, 8, 1, text);
        }

        using (scene)
        using (DrawingSnapshot2D snapshot = scene.CaptureSnapshot())
        {
            Assert.Equal(5, count);
            IReadOnlyList<DrawingSceneEntry2D> entries = ((IDrawingSceneSource2D)snapshot).Entries;
            if (capacity == 128)
            {
                Assert.Equal(4, entries.Count);
                Assert.Equal(2, Assert.IsType<ContentReferenceCommand2D>(Assert.Single(entries[1].Content.DirectCommands)).Instances.Count);
                Assert.Equal(2, Assert.IsType<ContentReferenceCommand2D>(Assert.Single(entries[3].Content.DirectCommands)).Instances.Count);
            }

            FillPathCommand2D[] commands = entries.SelectMany(entry => entry.Content.Commands).OfType<FillPathCommand2D>().ToArray();
            Assert.Equal([64f, 128f, 192f, 192f, 256f, 320f], commands.Select(command => command.State.Transform.M31));
            Assert.Equal([red.Paint, green.Paint, red.Paint, green.Paint, blue.Paint, red.Paint], commands.Select(command => command.Paint));
        }
    }

    /// <summary>A source tile prepares its own labels and rejects labels crossing its border.</summary>
    /// <returns>The tile-local text assertions.</returns>
    [Fact]
    public async Task DrawingTileOnlyPreparesItsOwnCompleteLabelsAsync()
    {
        using var device = new CpuGraphicsDevice();
        await using var text = new TextDrawingContext2D(device, new() { MaxCellSize = 32 });
        var circle = new PathBuilder2D();
        circle.MoveTo(new(0, 0));
        circle.LineTo(new(8, 0));
        circle.LineTo(new(8, 8));
        circle.LineTo(new(0, 8));
        circle.Close();
        Path2D path = circle.Build();
        var shape = new GlyphShape2D(path);
        var present = new SceneUnicodeSource(shape);
        var absent = new SceneUnicodeSource(shape);
        var paint = PaintGraph2D.Solid(new(1, 1, 1, 1));

        TextLayout2D Layout(string name, SceneUnicodeSource source)
        {
            var glyph = new GlyphPlacement2D(shape, Matrix3x2.Identity) { Unicode = new(source, 65) };
            return TextLayout2D.FromDrawings(name, new(0, 0, 8, 8), new(0, 0, 8, 8), 1, [new TextGeometry2D(path, paint) { Glyph = glyph }]);
        }

        static MapTileFeature Label(string name, int x) => new(null, MapGeometryType.Point, [new([new(x, 2048)], false)], [new("name", name)]);
        TextLayout2D actual = Layout("actual", present);
        TextLayout2D other = Layout("other", absent);
        var style = new MapStyle("recording", "tile-labels", new(0, 0, 0, 1), [MapStyleLayer.Labels("poi", new(new Dictionary<string, TextLayout2D> { ["actual"] = actual, ["other"] = other }))]);
        var tile = new MapTileContent([new("poi", 4096, [Label("actual", 2048), Label("other", 4095)])], "one", 0, 0);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        (DrawingScene2D scene, int count) = await MapSession.PrepareDrawingTileAsync(new(8, 201, 112), tile, style, 8, 1, text, deadline.Token);
        using (scene)
        {
            Assert.Equal(1, count);
            Assert.Equal(1, text.Statistics.Generations);
            Assert.True(text.TryGetDrawing(actual.GlyphRun!, out _));
            Assert.False(text.TryGetDrawing(other.GlyphRun!, out _));
            using DrawingSceneReadLease2D read = scene.Borrow();
            Assert.Equal(2, ((IDrawingSceneSource2D)read).Entries.Count);
        }
    }
}
