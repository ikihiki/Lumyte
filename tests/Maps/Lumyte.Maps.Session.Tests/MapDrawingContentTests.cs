using Lumyte.Graphics.Drawing2D;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Exercises asynchronous drawing publication with a manually pumped resource executor.</summary>
public sealed class MapDrawingContentTests
{
    /// <summary>A nearby acquired tile is prepared offscreen and reused when it becomes visible.</summary>
    /// <returns>The prefetch, drawing selection and cache reuse checks.</returns>
    [Fact]
    public async Task VirtualContentPreparesNearbyTilesWithoutDrawingThemAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("drawing-virtual-nearby", new Source(), [new Stage()], memory, runtime);
        await using var map = new MapSession(
            manager,
            new Tiles(1),
            Style(0),
            new() { SelectVisibleTiles = true, VirtualizeDrawingContent = true, DeferUnpreparedTileDrawing = true },
            [new(1, 0, 0), new(1, 1, 0)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.ReadyDrawingContents < 2 || map.PendingDrawingBuilds != 0)
        {
            map.Advance();
            await runtime.PumpAsync();
            await Task.Delay(1, deadline.Token);
        }

        Assert.Equal(2, map.PublishedTiles);
        Assert.Equal(1, map.ReadyVisibleTiles);
        Assert.Equal(1, map.VirtualPrefetchTiles);
        Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        long builds = map.VirtualContentBuilds;
        map.SetCamera(new(90, 66.51326044311186, 1));
        map.Advance();
        Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        Assert.Equal(builds, map.VirtualContentBuilds);
        Assert.Equal(0, map.VirtualPendingContents);
    }

    /// <summary>A scene adapter can request nearby inputs without also caching the older layer recordings.</summary>
    /// <returns>The visible-first and independent source prefetch checks.</returns>
    [Fact]
    public async Task SceneOwnedCommandsCanPrefetchSourcesAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("drawing-independent", new Source(), [new Stage()], memory, runtime);
        await using var map = new MapSession(
            manager,
            new Tiles(1),
            Style(0),
            new() { SelectVisibleTiles = true, VirtualizeDrawingContent = true, MaxRetainedDrawingCpuBytes = 0, MaxInFlightTiles = 1 },
            [new(1, 0, 0), new(1, 1, 0)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(90, 66.51326044311186, 1));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PublishedTiles < 2)
        {
            map.Advance();
            if (map.PublishedTiles == 1)
            {
                Assert.Equal(1, map.ReadyVisibleTiles);
            }

            await runtime.PumpAsync();
            await Task.Delay(1, deadline.Token);
        }

        using ResourceLease<MapTileContent>? neighbor = map.PinDrawingTile(new(1, 0, 0));
        Assert.NotNull(neighbor);
        Assert.Equal(1, map.VirtualPrefetchTiles);
        Assert.Equal(0, map.VirtualContentBuilds);
        Assert.Equal(0, map.RetainedDrawingCpuBytes);
    }

    /// <summary>Virtual content survives camera changes without duplicate construction.</summary>
    /// <returns>The viewport publication and reuse checks.</returns>
    [Fact]
    public async Task VirtualContentReusesPublishedDefinitionsAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("drawing-virtual", new Source(), [new Stage()], memory, runtime);
        await using var map = new MapSession(
            manager,
            new Tiles(),
            Style(0),
            new()
            {
                SelectVisibleTiles = true,
                VirtualizeDrawingContent = true,
                DeferUnpreparedTileDrawing = true,
            },
            [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptAsync(map);

        // The viewport may spend an entire advance querying before admitting the build.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (runtime.Pending == 0)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        Assert.Equal(1, map.VirtualContentBuilds);
        Assert.Equal(1, map.PendingDrawingBuilds);
        Assert.Empty(Record(map).Commands.OfType<FillPathCommand2D>());

        for (int index = 0; index < 8; index++)
        {
            map.Pan(new(1, 0));
            map.Advance();
        }

        Assert.Equal(1, map.VirtualContentBuilds);
        await runtime.PumpAsync();
        await PublishAsync(map, 1);
        FillPathCommand2D first = Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        map.Pan(new(-8, 0));
        map.Advance();
        FillPathCommand2D moved = Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        Assert.Same(first.Path, moved.Path);
        Assert.Equal(1, map.VirtualContentBuilds);
        Assert.True(map.VirtualContentHits > 0);
        Assert.InRange(map.RetainedDrawingCpuBytes + map.DrawingBuildReservedBytes, 1, 64 * 1024 * 1024);
    }

    /// <summary>An imported line layer keeps polygon outlines when retained content replaces direct recording.</summary>
    /// <param name="virtualize">Whether to use virtual content preparation.</param>
    /// <returns>The published stroke check.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PolygonOutlinesSurvivePublicationAsync(bool virtualize)
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("drawing-outline", new Source(), [new Stage()], memory, runtime);
        const string Json = """
            {"version":8,"sources":{"osm":{"type":"vector"}},"layers":[
              {"id":"shore","type":"line","source":"osm","source-layer":"water"}]}
            """;
        MapStyle style = MapLibreStyle.Parse(Json, "drawing", "v1", "osm");
        await using var map = new MapSession(manager, new Tiles(), style, new() { SelectVisibleTiles = true, VirtualizeDrawingContent = virtualize }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptAsync(map);
        map.Advance();
        Assert.Single(Record(map).Commands.OfType<StrokePathCommand2D>());
        await runtime.PumpAsync();
        await PublishAsync(map, 1);
        Assert.Single(Record(map).Commands.OfType<StrokePathCommand2D>());
    }

    /// <summary>A zoom filter must be reevaluated while the source tile stays the same.</summary>
    /// <returns>The fill disappears and returns across the threshold.</returns>
    [Fact]
    public async Task ZoomFilterBypassesRetainedGeometryAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("drawing-filter", new Source(), [new Stage()], memory, runtime);
        const string Json = """
            {"version":8,"sources":{"osm":{"type":"vector"}},"layers":[
              {"id":"water","type":"fill","source":"osm","source-layer":"water","filter":["<",["zoom"],0.5]}]}
            """;
        MapStyle style = MapLibreStyle.Parse(Json, "drawing", "v1", "osm");
        await using var map = new MapSession(manager, new Tiles(maxZoom: 1), style, new(), [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(0, 0, 0.25));
        await AdoptAsync(map);
        map.Advance();
        await runtime.PumpAsync();
        map.Advance();
        Assert.Equal(0, map.PendingDrawingBuilds);
        Assert.Equal(0, map.ReadyDrawingContents);
        Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        map.SetCamera(new(0, 0, 0.75));
        Assert.Empty(Record(map).Commands.OfType<FillPathCommand2D>());
        map.SetCamera(new(0, 0, 0.25));
        Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
    }

    /// <summary>Deferred tile recording emits a stable pending marker until asynchronous content is published.</summary>
    /// <returns>The pending and published drawing checks.</returns>
    [Fact]
    public async Task DeferredRecordingWaitsForPublishedContentAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("drawing-deferred", new Source(), [new Stage()], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(), Style(0), new() { DeferUnpreparedTileDrawing = true }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptAsync(map);
        map.Advance();
        DrawList2D pending = Record(map);
        Assert.Empty(pending.Commands.OfType<FillPathCommand2D>());
        Assert.Contains(pending.DirectCommands, command => command is ContentReferenceCommand2D { Instances.Count: 0 } && command.State.PreparationGroup is not null);
        await runtime.PumpAsync();
        await PublishAsync(map, 1);
        Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
    }

    /// <summary>Camera changes retain geometry, paint changes reuse paths, and stopping drains actual work.</summary>
    /// <param name="dense">Whether derived geometry exceeds the analysis reservation.</param>
    /// <returns>The deterministic publication and lifetime checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PublicationsReuseGeometryAndRejectObsoleteStylesAsync(bool dense)
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("drawing-content", new Source(), [new Stage(dense)], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(), Style(0), new(), [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptAsync(map);
        map.Advance();
        Assert.Equal(1, map.PendingDrawingBuilds);
        Assert.Equal(0, map.ReadyDrawingContents);
        Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        await runtime.PumpAsync();
        await PublishAsync(map, 1);
        FillPathCommand2D first = Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        map.Pan(new(3, 5));
        map.SetCamera(map.Camera with { Zoom = .5 });
        FillPathCommand2D moved = Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        Assert.Same(first.Path, moved.Path);
        Assert.NotEqual(first.State.Transform, moved.State.Transform);
        map.SetStyle(Style(1));
        map.Advance();
        Assert.Equal(1, map.PendingDrawingBuilds);
        map.SetStyle(Style(2));
        await runtime.PumpAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (runtime.Pending == 0)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        Assert.Null(map.DrawingBuildError);
        await runtime.PumpAsync();
        await PublishAsync(map, 2);
        FillPathCommand2D recolored = Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        Assert.Same(first.Path, recolored.Path);
        Assert.InRange(map.RetainedDrawingCpuBytes + map.DrawingBuildReservedBytes, 1, 64 * 1024 * 1024);
        map.SetStyle(Style(3));
        map.Advance();
        Task stopping = map.DisposeAsync().AsTask();
        Assert.False(stopping.IsCompleted);
        await runtime.PumpAsync();
        await stopping;
        Assert.Equal(0, map.PendingDrawingBuilds);
        Assert.Equal(0, map.RetainedDrawingCpuBytes);
    }

    /// <summary>Disabled or insufficient retained budgets keep the original recording path.</summary>
    /// <param name="budget">The retained CPU budget in bytes.</param>
    /// <param name="deferred">Whether optional asynchronous preparation is enabled.</param>
    /// <returns>The bounded fallback checks.</returns>
    [Theory]
    [InlineData(0, false)]
    [InlineData(4095, false)]
    [InlineData(0, true)]
    [InlineData(4095, true)]
    public async Task SmallBudgetsKeepDirectRecordingAsync(long budget, bool deferred)
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("drawing-budget", new Source(), [new Stage()], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(), Style(0), new() { MaxRetainedDrawingCpuBytes = budget, DeferUnpreparedTileDrawing = deferred }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptAsync(map);
        for (int index = 0; index < 10; index++)
        {
            map.Advance();
            await runtime.PumpAsync();
            await Task.Yield();
            Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
            Assert.InRange(map.RetainedDrawingCpuBytes + map.DrawingBuildReservedBytes, 0, budget);
        }

        Assert.Equal(0, map.ReadyDrawingContents);
    }

    /// <summary>Manager shutdown must wait for CPU work even when there are no resource references.</summary>
    /// <returns>The shared executor shutdown checks.</returns>
    [Fact]
    public async Task CpuWorkParticipatesInManagerLifetimeAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("cpu-lifetime", new Source(), [new Stage()], memory, runtime);
        var work = new Work();
        Task operation = manager.ExecuteCpuWorkAsync<MapTileContent>(work).AsTask();
        Assert.False(work.Executed);
        Assert.Throws<InvalidOperationException>(() => manager.DisposeAsync());
        await runtime.PumpAsync();
        await operation;
        Assert.True(work.Executed);
        await manager.DisposeAsync();
    }

    /// <summary>A failed per-content reservation must not retry just because the session has more free bytes.</summary>
    /// <param name="deferred">Whether pending contents use asynchronous publication.</param>
    /// <returns>The admission loop regression check.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OversizedContentDoesNotStarveLaterBuildsAsync(bool deferred)
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("oversized-content", new Source(), [new Stage(true, 150000)], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(), Style(0), new() { DeferUnpreparedTileDrawing = deferred }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptAsync(map);
        map.Advance();
        Record(map);
        int changes = 0;
        map.Changed += () => changes++;
        await runtime.PumpAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PendingDrawingBuilds != 0)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        Assert.NotNull(map.DrawingBuildError);
        Assert.True(changes > 0);
        Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        for (int index = 0; index < 10; index++)
        {
            map.Advance();
            Assert.Equal(0, map.PendingDrawingBuilds);
            Assert.Equal(0, map.DrawingBuildReservedBytes);
        }
    }

    /// <summary>Publishing must not evict the new result before the owner can record it.</summary>
    /// <param name="deferred">Whether pending contents use asynchronous publication.</param>
    /// <returns>The small-cache publication regression check.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PublicationGetsOneRecordingOpportunityAsync(bool deferred)
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("publish-cache", new Source(), [new Stage()], memory, runtime);
        var style = new MapStyle("drawing", "two-passes", new(0, 0, 0, 1), [new("water", new(0, 0, 1, 1)), new("water", new(1, 0, 0, .5f))]);
        await using var map = new MapSession(manager, new Tiles(), style, new() { MaxRetainedDrawingCpuBytes = 4096, DeferUnpreparedTileDrawing = deferred }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptAsync(map);
        map.Advance();
        Record(map);
        await runtime.PumpAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PendingDrawingBuilds != 0)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        Assert.Equal(1, map.ReadyDrawingContents);
        for (int index = 0; index < 4; index++)
        {
            Assert.Equal(2, Record(map).Commands.OfType<FillPathCommand2D>().Count());
            map.Advance();
            Assert.Equal(1, map.ReadyDrawingContents);
            Assert.Equal(0, map.PendingDrawingBuilds);
        }
    }

    private static MapStyle Style(float color) => new("drawing", color.ToString(System.Globalization.CultureInfo.InvariantCulture), new(0, 0, 0, 1), [new("water", new(color / 4, 0, 1, 1))]);

    private static DrawList2D Record(MapSession map)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        map.Record(canvas);
        return canvas.End();
    }

    private static async Task AdoptAsync(MapSession map)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PublishedTiles != 1)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }
    }

    private static async Task PublishAsync(MapSession map, int count)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.ReadyDrawingContents != count)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }
    }

    private sealed class Tiles(int zoom = 0, int? maxZoom = null) : MapTileSet("drawing", "v1", "drawing", zoom, maxZoom ?? zoom, "handmade", new("drawing"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new(id.Zoom == 0 ? "drawing/0" : $"drawing/{id.Zoom}/{id.X}/{id.Y}");
    }

    private sealed class Stage(bool dense = false, int vertices = 40000) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            MapPoint[] corners = [new(0, 0), new(512, 0), new(512, 512), new(0, 512)];
            MapPoint[] points = dense ? Enumerable.Range(0, vertices).Select(index => corners[index % 4]).ToArray() : corners;
            return ValueTask.FromResult(new MapTileContent([new("water", 512, [new(1, MapGeometryType.Polygon, [new([.. points], true)], [])])], "v1", 4096, 4096));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }

    private sealed class Source : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>("v1");
    }

    private sealed class Work : IResourceStreamWork
    {
        internal bool Executed { get; private set; }

        public ValueTask ExecuteAsync(CancellationToken cancellationToken)
        {
            Executed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Runtime : IResourceRuntime, IResourceExecutor
    {
        private readonly Queue<(IResourceStreamWork Work, CancellationToken Token, TaskCompletionSource Completion)> _pending = [];

        public IResourceExecutor Executor => this;

        internal int Pending => _pending.Count;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);

        public ValueTask StreamAsync(IResourceStreamWork work, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending.Enqueue((work, cancellationToken, completion));
            return new(completion.Task);
        }

        internal async Task PumpAsync()
        {
            while (_pending.TryDequeue(out (IResourceStreamWork Work, CancellationToken Token, TaskCompletionSource Completion) item))
            {
                try
                {
                    item.Token.ThrowIfCancellationRequested();
                    await item.Work.ExecuteAsync(item.Token);
                    item.Completion.SetResult();
                }
                catch (OperationCanceledException)
                {
                    item.Completion.SetCanceled(item.Token);
                }
                catch (Exception error)
                {
                    item.Completion.SetException(error);
                }
            }
        }
    }
}
