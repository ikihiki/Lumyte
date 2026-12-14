using System.Collections.Immutable;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Fixed-set world repetition and shared record/preflight eligibility regressions.</summary>
public sealed partial class MapRecordingTests
{
    /// <summary>Scene viewports retain invisible tile definitions and reuse them on a camera revisit.</summary>
    /// <returns>The completed real-adoption scene checks.</returns>
    [Fact]
    public async Task SceneViewportRetainsInvisibleTilesAndReusesCameraVisitsAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("scene-viewport", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(1, 2), Style(false), new() { MaxRetainedDrawingCpuBytes = 0 }, [new(1, 0, 0), new(1, 1, 0)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        await AdoptCountAsync(map, 2);
        using var drawing = new MapDrawingScene2D(map);
        await UpdateSceneAsync(drawing);
        Assert.Equal(1, drawing.ContentBuilds);
        DrawList2D first;
        DrawingNodeId2D firstNode;
        using (DrawingSceneReadLease2D read = drawing.Scene.Borrow())
        {
            DrawingSceneEntry2D tile = Assert.Single(((IDrawingSceneSource2D)read).Entries, entry => entry.LocalGeometryBounds is not null);
            first = tile.Content;
            firstNode = tile.Node;
            Assert.Throws<InvalidOperationException>(() => drawing.Update());
        }

        map.Pan(new(8, 4));
        await UpdateSceneAsync(drawing);
        Assert.Equal(1, drawing.ContentBuilds);
        map.SetCamera(new(90, 66.51326044311186, 1));
        await UpdateSceneAsync(drawing);
        Assert.Equal(2, drawing.RetainedTiles);
        using (DrawingSceneReadLease2D read = drawing.Scene.Borrow())
        {
            Assert.False(Assert.Single(((IDrawingSceneSource2D)read).Entries, entry => entry.Node == firstNode).Visible);
        }

        map.SetCamera(new(-90, 66.51326044311186, 1));
        await UpdateSceneAsync(drawing);
        Assert.Equal(2, drawing.ContentBuilds);
        using (DrawingSceneReadLease2D read = drawing.Scene.Borrow())
        {
            DrawingSceneEntry2D returned = Assert.Single(((IDrawingSceneSource2D)read).Entries, entry => entry.Node == firstNode);
            Assert.True(returned.Visible);
            Assert.Same(first, returned.Content);
        }

        map.SetCamera(map.Camera with { Zoom = 1.25 });
        await UpdateSceneAsync(drawing);
        Assert.True(drawing.ContentBuilds > 2);
        Assert.InRange(drawing.RetainedCpuBytes, 1, drawing.MaxCpuBytes);
    }

    /// <summary>Camera movement changes placement while immutable tile-local paths remain shared.</summary>
    /// <returns>The deterministic path identity and zoom invalidation checks.</returns>
    [Fact]
    public async Task PanReusesLocalPathsAndZoomInvalidatesAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("path-reuse", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(1, 2), Style(false), new(), [new(1, 0, 0)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        await AdoptCountAsync(map, 1);
        FillPathCommand2D first = Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        map.Pan(new(8, 4));
        FillPathCommand2D moved = Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        Assert.Same(first.Path, moved.Path);
        Assert.NotEqual(first.State.Transform, moved.State.Transform);
        Assert.True((moved.Path.OptimizationHints & PathOptimizationHints2D.ReuseGeometry) != 0);
        map.SetCamera(map.Camera with { Zoom = 1.25 });
        FillPathCommand2D zoomed = Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        Assert.NotSame(first.Path, zoomed.Path);
    }

    /// <summary>Finite known IDs are selected before I/O, with exact viewport boundaries and integer source zoom.</summary>
    /// <returns>The deterministic movement and acquisition checks.</returns>
    [Fact]
    public async Task VisibleFiniteUniverseSelectsSourceZoomAndSharesRepeatedWorldsAsync()
    {
        await using var memory = new MemoryManager();
        var stage = new Stage(false);
        await using var manager = new ResourceManager("visible", new Source(), [stage], memory, new Runtime());
        MapTileId[] universe = [new(1, 0, 0), new(1, 1, 0), new(2, 0, 0), new(2, 3, 0)];
        await using var map = new MapSession(manager, new Tiles(1, 2), Style(false), new() { SelectVisibleTiles = true }, universe);
        map.SetViewport(new(512, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        Assert.Equal([new MapTileId(1, 0, 0)], map.VisibleTiles);
        Assert.Equal(0, stage.Builds);
        await AdoptCountAsync(map, 1);
        Assert.Equal(1, stage.Builds);
        map.SetCamera(new(179, 66.51326044311186, 1.9));
        Assert.Equal(1, map.SourceZoom);
        Assert.Equal(universe.Take(2), map.VisibleTiles);
        await AdoptCountAsync(map, 2);
        map.SetCamera(new(-179, 66.51326044311186, 1.9));
        Assert.Equal(universe.Take(2), map.VisibleTiles);
        map.SetViewport(new(3000, 128));
        Assert.Equal(2, map.VisibleTiles.Count);
        map.Advance();
        Assert.Equal(2, stage.Builds);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-135, 80, 2));
        Assert.Equal(2, map.SourceZoom);
        Assert.Equal([new MapTileId(2, 0, 0)], map.VisibleTiles);
        await AdoptCountAsync(map, 3);
        Assert.Equal(2, Record(map).Count);
        map.SetCamera(new(0, 80, 2));
        Assert.Empty(map.VisibleTiles);
        Assert.Equal(1, Record(map).Count);
        map.SetViewport(default);
        map.SetCamera(new(135, 80, 2));
        map.Advance();
        Assert.Empty(map.VisibleTiles);
        Assert.Equal(3, stage.Builds);
        map.SetViewport(new(128, 128));
        await AdoptCountAsync(map, 4);
        Assert.Equal(4, stage.Builds);
        Assert.Equal(2, Record(map).Count);
        map.SetCamera(new(-135, 80, 2));
        map.Advance();
        Assert.Equal(4, stage.Builds);
    }

    /// <summary>Both already-loaded sides remain visible near either dateline without new demand.</summary>
    /// <returns>The retained fixed-set checks.</returns>
    [Fact]
    public async Task FixedLoadedTilesRepeatAtBothDatelineSidesAsync()
    {
        await using var memory = new MemoryManager();
        var stage = new Stage(false);
        await using var manager = new ResourceManager("world-wrap", new Source(), [stage], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(1), Style(false), new(), [new(1, 0, 0), new(1, 1, 0)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(0, 66.51326044311186, 1));
        await AdoptAsync(map);
        foreach (double longitude in new[] { 179.0, -179.0 })
        {
            map.SetCamera(new(longitude, 66.51326044311186, 1));
            Assert.Equal(3, Record(map).Count);
            Assert.Equal(2, stage.Builds);
            Assert.Equal(2, map.PublishedTiles);
        }

        map.SetViewport(new(2100, 128));
        Assert.True(Record(map).Count >= 5);
        Assert.Equal(2, stage.Builds);
    }

    /// <summary>Offscreen tiles and geometrically ineligible paint features do not consume path conversion budget.</summary>
    /// <returns>The tight-budget rendering checks.</returns>
    [Fact]
    public async Task DenseOffscreenAndPaintIneligibleFeaturesDoNotRejectSmallVisibleMapAsync()
    {
        await using var memory = new MemoryManager();
        var stage = new Stage(true);
        await using var manager = new ResourceManager("record-budget", new Source(), [stage], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(2), Style(true), new() { MaxRecordingCpuBytes = 4096 }, [new(2, 2, 1), new(2, 2, 3)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(45, 40, 2));
        await AdoptAsync(map);
        Assert.Equal(2, Record(map).Count);
        map.SetCamera(new(45, -80, 2));
        Assert.Throws<InvalidOperationException>(() => Record(map));
        map.SetViewport(default);
        Assert.Equal(0, Record(map).Count);
    }

    /// <summary>Points use logical-pixel circles and never become line strokes or polygon fills.</summary>
    /// <returns>The recording and preflight assertions.</returns>
    [Fact]
    public async Task PointCirclesUseDedicatedStyleAndRecordingBudgetAsync()
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("points", new Source(), [new Stage(false)], memory, new Runtime());
        var style = new MapStyle("recording", "points", new(0, 0, 0, 1), [new("poi", new(1, 0, 0, 1), pointRadius: 6), new("poi", new(0, 1, 0, 1)), new("poi", new(0, 0, 1, 1), new StrokeStyle2D { Width = 2 })]);
        await using var map = new MapSession(manager, new Tiles(0, 2), style, new(), [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptCountAsync(map, 1);
        DrawList2D list = Record(map);
        Assert.Equal(3, list.Count);
        map.SetCamera(new(0, 0, 1));
        Assert.Equal(3, Record(map).Count);
        await using var tight = new MapSession(manager, new Tiles(0), style, new() { MaxRecordingCpuBytes = 4096 }, [new(0, 0, 0)]);
        tight.SetViewport(new(128, 128));
        await AdoptCountAsync(tight, 1);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => tight.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Invalid point sizes and incompatible paints fail at style construction.</summary>
    [Fact]
    public void PointStylesValidateRadiusAndStroke()
    {
        foreach (float radius in new[] { 0f, -1, float.NaN, float.PositiveInfinity, float.MaxValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new MapStyleLayer("poi", new(1, 0, 0, 1), pointRadius: radius));
        }

        Assert.Throws<ArgumentException>(() => new MapStyleLayer("poi", new(1, 0, 0, 1), new StrokeStyle2D { Width = 1 }, 3));
    }

    /// <summary>Exact string attributes select prepared snapshots; absent names do not become arbitrary text.</summary>
    /// <returns>The text recording and budget assertions.</returns>
    [Fact]
    public async Task PreparedPointLabelsUseAttributesAndPreflightAsync()
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(20, 0));
        builder.LineTo(new(20, 10));
        builder.Close();
        Path2D glyph = builder.Build();
        var layout = TextLayout2D.FromDrawings("東京", new(0, 0, 20, 10), new(0, 0, 20, 10), 1, [new TextGeometry2D(glyph, PaintGraph2D.Solid(new(1, 1, 1, 1)))]);
        var catalog = new Dictionary<string, TextLayout2D> { ["東京"] = layout };
        var labels = new MapLabelStyle(catalog, offset: new(8, -10));
        catalog.Clear();
        var style = new MapStyle("recording", "labels", new(0, 0, 0, 1), [MapStyleLayer.Labels("poi", labels)]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("labels", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(0, 2), style, new(), [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptCountAsync(map, 1);
        Assert.Equal(3, Record(map).Count);
        map.SetCamera(new(0, 0, 1));
        Assert.Equal(3, Record(map).Count);
        map.SetViewport(new(2100, 128));
        Assert.True(Record(map).Count > 3);

        var missing = new MapStyle("recording", "missing", new(0, 0, 0, 1), [MapStyleLayer.Labels("poi", new MapLabelStyle(new Dictionary<string, TextLayout2D>(), "missing"))]);
        await using var empty = new MapSession(manager, new Tiles(0), missing, new(), [new(0, 0, 0)]);
        empty.SetViewport(new(128, 128));
        await AdoptCountAsync(empty, 1);
        Assert.Equal(1, Record(empty).Count);

        await using var tight = new MapSession(manager, new Tiles(0), style, new() { MaxRecordingCpuBytes = 4096 }, [new(0, 0, 0)]);
        tight.SetViewport(new(128, 128));
        await AdoptCountAsync(tight, 1);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => tight.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Only half-open owner anchors label; scalar attributes are never implicitly converted.</summary>
    /// <param name="numeric">Whether the attribute is a non-string scalar.</param>
    /// <returns>The owner and attribute assertions.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LabelsUseOwnerAnchorsAndStringAttributesAsync(bool numeric)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(10, 0));
        builder.LineTo(new(10, 10));
        builder.Close();
        var layout = TextLayout2D.FromDrawings("東京", new(0, 0, 10, 10), new(0, 0, 10, 10), 1, [new TextGeometry2D(builder.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)))]);
        var style = new MapStyle("recording", "owner-labels", new(0, 0, 0, 1), [MapStyleLayer.Labels("poi", new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["東京"] = layout }))]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("owner-labels", new Source(), [new Stage(false, true, numeric ? 42 : "東京")], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(0), style, new(), [new(0, 0, 0)]);
        map.SetViewport(new(512, 128));
        await AdoptCountAsync(map, 1);
        Assert.Equal(numeric ? 1 : 2, Record(map).Count);
        map.SetCamera(new(179, 0, 0));
        Assert.Equal(numeric ? 1 : 2, Record(map).Count);
    }

    /// <summary>Catalog validation rejects incorrect keys, excessive entries, nonfinite offsets and unsupported drawings.</summary>
    [Fact]
    public void LabelCatalogValidation()
    {
        var layout = TextLayout2D.FromDrawings("name", default, default, 0, []);
        Assert.Throws<ArgumentException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["other"] = layout }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), offset: new(float.NaN, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), maxLayouts: 0));
        var color = TextLayout2D.FromDrawings("color", default, default, 1, [new TextPaintGeometry2D(PaintGraph2D.Solid(new(1, 0, 0, 1)), default)]);
        Assert.Throws<ArgumentException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["color"] = color }));
    }

    private static async Task AdoptCountAsync(MapSession map, int count)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PublishedTiles != count)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }
    }

    private static DrawList2D Record(MapSession map)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        map.Record(canvas);
        return canvas.End();
    }

    private static MapStyle Style(bool roads)
    {
        MapStyleLayer[] layers = roads
            ? [new("water", new(0, 0, 1, 1)), new("roads", new(1, 0, 0, 1), new StrokeStyle2D { Width = 2 })]
            : [new("water", new(0, 0, 1, 1))];
        return new("recording", "v1", new(0, 0, 0, 1), layers);
    }

    private static async Task AdoptAsync(MapSession map)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PublishedTiles != 2)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }
    }

    private sealed class Tiles(int zoom, int? maximum = null) : MapTileSet("recording", "v1", "recording", zoom, maximum ?? zoom, "handmade", new("recording"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"recording/{id.Zoom}/{id.X}/{id.Y}");
    }

    private sealed class Stage(bool dense, bool seam = false, object? labelValue = null) : IResourceSourceStage<MapTileContent>
    {
        internal int Builds { get; private set; }

        internal int Releases { get; private set; }

        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Builds++;
            var polygon = new MapTileFeature(1, MapGeometryType.Polygon, [new([new(-1024, -1024), new(2048, -1024), new(2048, 2048), new(-1024, 2048)], false)], []);
            bool offscreen = dense && context.Address.Id.Value!.EndsWith('3');
            ImmutableArray<MapTileFeature> water = offscreen ? Enumerable.Repeat(polygon, 1000).ToImmutableArray() : [polygon];
            ImmutableArray<MapTileFeature> ineligible = dense ? Enumerable.Repeat(polygon, 1000).ToImmutableArray() : [];
            return ValueTask.FromResult(new MapTileContent([new("water", 1024, water), new("roads", 1024, ineligible), new("poi", 1024, [new MapTileFeature(2, MapGeometryType.Point, [new(seam ? [new(0, 512), new(1024, 512), new(-1, 512)] : [new(512, 512), new(520, 512)], false)], [new("name", labelValue ?? "東京")])])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource)
        {
            Releases++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Source : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>("v1");
    }

    private sealed class Runtime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        internal int SubmittingThread { get; private set; }

        internal int WorkerThread { get; private set; }

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);

        public ValueTask StreamAsync(IResourceStreamWork work, CancellationToken cancellationToken)
        {
            SubmittingThread = Environment.CurrentManagedThreadId;
            return new(Task.Run(
                async () =>
                {
                    WorkerThread = Environment.CurrentManagedThreadId;
                    await work.ExecuteAsync(cancellationToken);
                },
                cancellationToken));
        }
    }
}
