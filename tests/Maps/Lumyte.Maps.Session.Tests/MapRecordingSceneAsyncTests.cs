using System.Numerics;
using Lumyte.Execution;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks bounded background scene preparation and serialized publication.</summary>
public sealed partial class MapRecordingTests
{
    /// <summary>Repeated pans retain one worker and publish the newest owner state after completion.</summary>
    /// <returns>The executor admission and final placement checks.</returns>
    [Fact]
    public async Task ScenePreparationCoalescesPansWithoutBlockingUpdateAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new SceneRuntime();
        await using var manager = new ResourceManager("scene-async-pan", new Source(), [new Stage(false)], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(1, 2), Style(false), new() { MaxRetainedDrawingCpuBytes = 0 }, [new(1, 0, 0)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        await AdoptCountAsync(map, 1);
        using var drawing = new MapDrawingScene2D(map);
        try
        {
            drawing.Update();
            Assert.Equal(1, runtime.Pending);
            Assert.Equal(1, drawing.PendingMapPreparations);
            Assert.Equal(0, drawing.ContentBuilds);
            Assert.Equal(0, runtime.Executed);
            for (int index = 0; index < 20; index++)
            {
                map.Pan(new(.25f, .125f));
                drawing.Update();
                Assert.Equal(1, runtime.Scheduled);
                Assert.Equal(1, drawing.PendingMapPreparations);
            }

            await CompleteSceneAsync(drawing, runtime);
            Assert.InRange(runtime.Scheduled, 1, 2);
            Assert.Equal(1, runtime.MaximumPending);
            Assert.True(drawing.MapPreparationBuilds > 0);
            Assert.True(drawing.MapPreparationMilliseconds >= 0);
            AssertSceneMatchesRecord(map, drawing);
        }
        finally
        {
            await runtime.DrainAsync();
        }
    }

    /// <summary>Results prepared for an obsolete style or zoom never enter the live scene.</summary>
    /// <param name="zoom">Whether to replace zoom instead of the style.</param>
    /// <returns>The stale result and final content checks.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScenePreparationRejectsStaleStyleAndZoomAsync(bool zoom)
    {
        await using var memory = new MemoryManager();
        var runtime = new SceneRuntime();
        await using var manager = new ResourceManager("scene-async-stale", new Source(), [new Stage(false)], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(1, 2), Style(false), new() { MaxRetainedDrawingCpuBytes = 0 }, [new(1, 0, 0)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        await AdoptCountAsync(map, 1);
        using var drawing = new MapDrawingScene2D(map);
        try
        {
            drawing.Update();
            Assert.Equal(1, runtime.Pending);
            if (zoom)
            {
                map.SetCamera(map.Camera with { Zoom = 1.25 });
            }
            else
            {
                map.SetStyle(new("recording", "green", new(0, 0, 0, 1), [new("water", new(0, 1, 0, 1))]));
            }

            drawing.Update();
            Assert.Equal(1, runtime.Scheduled);
            await runtime.RunNextAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (runtime.Scheduled < 2)
            {
                drawing.Update();
                Assert.Equal(0, drawing.RetainedTiles);
                Assert.Null(drawing.MapPreparationError);
                await Task.Delay(1, deadline.Token);
            }

            await CompleteSceneAsync(drawing, runtime);
            Assert.Equal(2, runtime.Scheduled);
            AssertSceneMatchesRecord(map, drawing);
        }
        finally
        {
            await runtime.DrainAsync();
        }
    }

    /// <summary>Adopting a new source zoom invalidates a still-running old source snapshot.</summary>
    /// <returns>The source membership and publication checks.</returns>
    [Fact]
    public async Task ScenePreparationRejectsAnObsoleteSourceSnapshotAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new SceneRuntime();
        await using var manager = new ResourceManager("scene-async-source", new Source(), [new SceneSourceStage()], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(0, 1), Style(false), new() { SelectVisibleTiles = true, MaxRetainedDrawingCpuBytes = 0 }, [new(0, 0, 0), new(1, 1, 1)]);
        map.SetViewport(new(128, 128));
        await AdoptCountAsync(map, 1);
        using var drawing = new MapDrawingScene2D(map);
        try
        {
            drawing.Update();
            Assert.Equal(1, runtime.Pending);
            map.SetCamera(map.Camera with { Zoom = 1 });
            await AdoptCountAsync(map, 2);
            drawing.Update();
            Assert.Equal(1, runtime.Scheduled);
            await runtime.RunNextAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (runtime.Scheduled < 2)
            {
                drawing.Update();
                Assert.Equal(0, drawing.RetainedTiles);
                await Task.Delay(1, deadline.Token);
            }

            await CompleteSceneAsync(drawing, runtime);
            Assert.Equal(1, map.SourceZoom);
            AssertSceneMatchesRecord(map, drawing);
        }
        finally
        {
            await runtime.DrainAsync();
        }
    }

    /// <summary>Disposal cancels publication while accepted CPU work continues to pin source resources.</summary>
    /// <returns>The scene borrowing and source release checks.</returns>
    [Fact]
    public async Task ScenePreparationDisposalPinsSourcesUntilWorkerCompletionAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new SceneRuntime();
        var stage = new Stage(false);
        await using var manager = new ResourceManager("scene-async-dispose", new Source(), [stage], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(0), Style(false), new() { MaxRetainedDrawingCpuBytes = 0 }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptCountAsync(map, 1);
        using var scene = new DrawingScene2D();
        using var drawing = new MapDrawingScene2D(map, scene, scene.Root, 0);
        try
        {
            drawing.Update();
            Assert.Equal(1, runtime.Pending);
            drawing.Dispose();
            Assert.Throws<ObjectDisposedException>(() => drawing.Update());
            using DrawingSceneReadLease2D read = scene.Borrow();
            DrawingSceneEntry2D[] entries = ((IDrawingSceneSource2D)read).Entries.ToArray();
            Task stopping = map.DisposeAsync().AsTask();
            await manager.TrimAsync();
            Assert.Equal(0, stage.Releases);
            await runtime.RunNextAsync();
            await stopping;
            await manager.TrimAsync();
            Assert.Equal(1, stage.Releases);
            Assert.Equal(entries, ((IDrawingSceneSource2D)read).Entries);
            Assert.Equal(0, drawing.RetainedTiles);
            Assert.Equal(0, drawing.ContentBuilds);
        }
        finally
        {
            await runtime.DrainAsync();
        }
    }

    /// <summary>Temporary executor saturation retries on the next update without a camera or source revision.</summary>
    /// <returns>The retry and publication checks.</returns>
    [Fact]
    public async Task ScenePreparationRetriesTransientAdmissionWithoutRevisionChangeAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new SceneRuntime { RejectOnce = true };
        await using var manager = new ResourceManager("scene-async-retry", new Source(), [new Stage(false)], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(0), Style(false), new() { MaxRetainedDrawingCpuBytes = 0 }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptCountAsync(map, 1);
        using var drawing = new MapDrawingScene2D(map);
        try
        {
            ulong revision = map.DisplayRevision;
            drawing.Update();
            Assert.Equal(1, runtime.Attempts);
            Assert.Equal(0, runtime.Pending);
            await CompleteSceneAsync(drawing, runtime);
            Assert.Equal(revision, map.DisplayRevision);
            Assert.Equal(2, runtime.Attempts);
            Assert.Equal(1, runtime.Executed);
            AssertSceneMatchesRecord(map, drawing);
        }
        finally
        {
            await runtime.DrainAsync();
        }
    }

    /// <summary>Cold scene content yields room for later preparation instead of permanently exhausting admission.</summary>
    /// <returns>The repeated pan, eviction and reservation checks.</returns>
    [Fact]
    public async Task ScenePreparationEvictsColdContentsBeforeReservingNextPlanAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new SceneRuntime();
        await using var manager = new ResourceManager("scene-async-budget", new Source(), [new Stage(false)], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(2), Style(false), new() { MaxRetainedDrawingCpuBytes = 0 }, [new(2, 0, 0), new(2, 1, 0), new(2, 2, 0), new(2, 3, 0)]);
        map.SetViewport(new(128, 128));
        map.SetCamera(new(-135, 79.17133464081945, 2));
        await AdoptCountAsync(map, 4);
        using var drawing = new MapDrawingScene2D(map, maxCpuBytes: 12000);
        try
        {
            foreach (double longitude in new[] { -135.0, -45.0, 45.0, 135.0, -135.0, 135.0 })
            {
                map.SetCamera(new(longitude, 79.17133464081945, 2));
                await CompleteSceneAsync(drawing, runtime);
                AssertSceneMatchesRecord(map, drawing);
                Assert.InRange(drawing.RetainedCpuBytes + drawing.MapPreparationRetainedBytes + drawing.MapPreparationReservedBytes, 1, drawing.MaxCpuBytes);
            }

            Assert.True(drawing.Evictions > 0);
            Assert.Equal(1, runtime.MaximumPending);
        }
        finally
        {
            await runtime.DrainAsync();
        }
    }

    /// <summary>The ordinary scene runtime executes preparation on a different thread from a dedicated map owner.</summary>
    /// <returns>The actual worker thread and publication checks.</returns>
    [Fact]
    public async Task ScenePreparationRunsOutsideTheSubmittingOwnerThreadAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new Runtime();
        await using var manager = new ResourceManager("scene-async-thread", new Source(), [new Stage(false)], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(0), Style(false), new() { MaxRetainedDrawingCpuBytes = 0 }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptCountAsync(map, 1);
        using var drawing = new MapDrawingScene2D(map);
        Exception? failure = null;
        var owner = new Thread(() =>
        {
            try
            {
                drawing.Update();
            }
            catch (Exception error)
            {
                failure = error;
            }
        });
        owner.Start();
        Assert.True(owner.Join(TimeSpan.FromSeconds(10)));
        Assert.Null(failure);
        await UpdateSceneAsync(drawing);
        Assert.Equal(owner.ManagedThreadId, runtime.SubmittingThread);
        Assert.NotEqual(0, runtime.WorkerThread);
        Assert.NotEqual(runtime.SubmittingThread, runtime.WorkerThread);
        AssertSceneMatchesRecord(map, drawing);
    }

    /// <summary>Continuous large pans allow completed geometry to appear while only the newest label plan is queued.</summary>
    /// <returns>The bounded admission and eventual label publication checks.</returns>
    [Fact]
    public async Task ScenePreparationMakesProgressDuringContinuousLargePansAsync()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(10, 0));
        path.LineTo(new(10, 10));
        path.Close();
        var layout = TextLayout2D.FromDrawings("東京", new(0, 0, 10, 10), new(0, 0, 10, 10), 1, [new TextGeometry2D(path.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)))]);
        var style = new MapStyle("recording", "moving-labels", new(0, 0, 0, 1), [new("water", new(0, 0, 1, 1)), MapStyleLayer.Labels("poi", new(new Dictionary<string, TextLayout2D> { ["東京"] = layout }))]);
        await using var memory = new MemoryManager();
        var runtime = new SceneRuntime();
        await using var manager = new ResourceManager("scene-async-moving", new Source(), [new Stage(false)], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(0), style, new() { MaxRetainedDrawingCpuBytes = 0 }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptCountAsync(map, 1);
        using var drawing = new MapDrawingScene2D(map);
        try
        {
            drawing.Update();
            for (int index = 0; index < 30; index++)
            {
                map.Pan(new(index % 2 == 0 ? 96 : -96, 0));
                drawing.Update();
                Assert.Null(drawing.MapPreparationError);
                if (runtime.Pending != 0)
                {
                    await runtime.RunNextAsync();
                }

                await Task.Delay(1);
            }

            Assert.True(drawing.ContentBuilds > 0);
            Assert.Equal(1, runtime.MaximumPending);
            await CompleteSceneAsync(drawing, runtime);
            Assert.True(drawing.RetainedLabels > 0);
            Assert.Equal(0, drawing.PendingMapPreparations);
        }
        finally
        {
            await runtime.DrainAsync();
        }
    }

    /// <summary>Screen-space paint overlays remain charged while replacements are pending and replace their old charge once.</summary>
    /// <returns>The retained overlay accounting checks across zoom, pan and disposal.</returns>
    [Fact]
    public async Task ScenePreparationRetainsOverlayChargeAcrossPendingReplacementsAsync()
    {
        var gradient = PaintGraph2D.LinearGradient(Vector2.Zero, new(128, 0), [new(0, new(1, 0, 0, 1)), new(1, new(0, 0, 1, 1))]);
        var style = new MapStyle("recording", "gradient", new(0, 0, 0, 1), [new("water", new(1, 1, 1, 1), paint: gradient)]);
        await using var memory = new MemoryManager();
        var runtime = new SceneRuntime();
        await using var manager = new ResourceManager("scene-async-overlay", new Source(), [new Stage(false)], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(0, 1), style, new() { MaxRetainedDrawingCpuBytes = 0 }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptCountAsync(map, 1);
        using var drawing = new MapDrawingScene2D(map);
        try
        {
            await CompleteSceneAsync(drawing, runtime);
            Assert.Equal(0, drawing.RetainedTiles);
            Assert.Equal(0, drawing.RetainedLabels);
            long retained = drawing.RetainedCpuBytes;
            Assert.True(retained >= 1024);
            foreach (double zoom in new[] { .25, .5, 0 })
            {
                map.SetCamera(map.Camera with { Zoom = zoom });
                drawing.Update();
                Assert.Equal(1, drawing.PendingMapPreparations);
                Assert.Equal(retained, drawing.RetainedCpuBytes);
                await CompleteSceneAsync(drawing, runtime);
                Assert.Equal(retained, drawing.RetainedCpuBytes);
            }

            for (int index = 0; index < 3; index++)
            {
                map.Pan(new(2, 1));
                drawing.Update();
                Assert.Equal(1, drawing.PendingMapPreparations);
                Assert.Equal(retained, drawing.RetainedCpuBytes);
                await CompleteSceneAsync(drawing, runtime);
                Assert.Equal(retained, drawing.RetainedCpuBytes);
            }

            drawing.Dispose();
            Assert.Equal(0, drawing.RetainedCpuBytes);
            Assert.Equal(0, drawing.MapPreparationRetainedBytes);
            Assert.Equal(0, drawing.MapPreparationReservedBytes);
        }
        finally
        {
            await runtime.DrainAsync();
        }
    }

    /// <summary>The public target size follows current demand even while the first or replacement scene is still preparing.</summary>
    /// <returns>The immediate requested-size and eventual scene-placement checks.</returns>
    [Fact]
    public async Task SceneRequestedViewportSizeTracksPendingPreparationAsync()
    {
        await using var memory = new MemoryManager();
        var runtime = new SceneRuntime();
        await using var manager = new ResourceManager("scene-async-size", new Source(), [new Stage(false)], memory, runtime);
        await using var map = new MapSession(manager, new Tiles(0), Style(false), new() { MaxRetainedDrawingCpuBytes = 0 }, [new(0, 0, 0)]);
        map.SetViewport(new(128, 128));
        await AdoptCountAsync(map, 1);
        using var drawing = new MapDrawingScene2D(map);
        try
        {
            drawing.Update();
            Assert.Equal(1, drawing.PendingMapPreparations);
            Assert.Equal(0, drawing.ContentBuilds);
            Assert.Equal(new Vector2(128, 128), drawing.ViewportSize);
            map.SetViewport(new(192, 96));
            drawing.Update();
            Assert.Equal(1, runtime.Scheduled);
            Assert.Equal(1, drawing.PendingMapPreparations);
            Assert.Equal(new Vector2(192, 96), drawing.ViewportSize);
            await CompleteSceneAsync(drawing, runtime);
            Assert.Equal(new Vector2(192, 96), drawing.ViewportSize);
            AssertSceneMatchesRecord(map, drawing);

            map.SetViewport(new(240, 112));
            drawing.Update();
            Assert.Equal(1, drawing.PendingMapPreparations);
            Assert.Equal(new Vector2(240, 112), drawing.ViewportSize);
            await CompleteSceneAsync(drawing, runtime);
            Assert.Equal(new Vector2(240, 112), drawing.ViewportSize);
            AssertSceneMatchesRecord(map, drawing);
        }
        finally
        {
            await runtime.DrainAsync();
        }
    }

    private static async Task UpdateSceneAsync(MapDrawingScene2D drawing)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        do
        {
            drawing.Update();
            Assert.Null(drawing.MapPreparationError);
            if (drawing.PendingMapPreparations == 0)
            {
                return;
            }

            await Task.Delay(1, deadline.Token);
        }
        while (true);
    }

    private static async Task CompleteSceneAsync(MapDrawingScene2D drawing, SceneRuntime runtime)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        do
        {
            drawing.Update();
            Assert.Null(drawing.MapPreparationError);
            if (drawing.PendingMapPreparations == 0)
            {
                return;
            }

            if (runtime.Pending != 0)
            {
                await runtime.RunNextAsync();
            }

            await Task.Delay(1, deadline.Token);
        }
        while (true);
    }

    private static void AssertSceneMatchesRecord(MapSession map, MapDrawingScene2D drawing)
    {
        FillPathCommand2D expected = Assert.Single(Record(map).Commands.OfType<FillPathCommand2D>());
        using DrawingSceneReadLease2D read = drawing.Scene.Borrow();
        DrawingSceneEntry2D entry = Assert.Single(((IDrawingSceneSource2D)read).Entries, entry => entry.Visible && entry.LocalGeometryBounds is not null);
        FillPathCommand2D actual = Assert.Single(entry.Content.Commands.OfType<FillPathCommand2D>());
        Assert.Equal(expected.Path.Segments, actual.Path.Segments);
        Assert.Equal(expected.Paint.Root, actual.Paint.Root);
        Matrix3x2 transform = actual.State.Transform * entry.Transform;
        Assert.InRange(Vector2.Distance(Vector2.Transform(Vector2.Zero, expected.State.Transform), Vector2.Transform(Vector2.Zero, transform)), 0, .001f);
        Assert.InRange(Math.Abs(expected.State.Transform.M11 - transform.M11), 0, .00001f);
        Assert.Null(drawing.MapPreparationError);
        Assert.True(drawing.IsMapPresentationReady);
    }

    private sealed class SceneSourceStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            bool detailed = context.Address.Id.Value!.Contains("/1/", StringComparison.Ordinal);
            MapTilePath contour = detailed ? new([new(0, 0), new(1024, 0), new(512, 1024)], false) : new([new(-1024, -1024), new(2048, -1024), new(2048, 2048), new(-1024, 2048)], false);
            return ValueTask.FromResult(new MapTileContent([new("water", 1024, [new MapTileFeature(1, MapGeometryType.Polygon, [contour], [])])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }

    private sealed class SceneRuntime : IResourceRuntime, IResourceExecutor
    {
        private readonly Queue<(IResourceStreamWork Work, CancellationToken Token, TaskCompletionSource Completion)> _pending = [];

        public IResourceExecutor Executor => this;

        internal int Pending => _pending.Count;

        internal bool RejectOnce { get; set; }

        internal int Attempts { get; private set; }

        internal int Scheduled { get; private set; }

        internal int Executed { get; private set; }

        internal int MaximumPending { get; private set; }

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);

        public ValueTask StreamAsync(IResourceStreamWork work, CancellationToken cancellationToken)
        {
            Attempts++;
            if (RejectOnce)
            {
                RejectOnce = false;
                return ValueTask.FromException(new ExecutionQueueFullException("deterministic scene admission rejection"));
            }

            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending.Enqueue((work, cancellationToken, completion));
            Scheduled++;
            MaximumPending = Math.Max(MaximumPending, Pending);
            return new(completion.Task);
        }

        internal async Task RunNextAsync()
        {
            (IResourceStreamWork work, CancellationToken token, TaskCompletionSource completion) = _pending.Dequeue();
            try
            {
                token.ThrowIfCancellationRequested();
                Executed++;
                await work.ExecuteAsync(token);
                completion.SetResult();
            }
            catch (OperationCanceledException)
            {
                completion.SetCanceled(token);
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        }

        internal async Task DrainAsync()
        {
            while (Pending != 0)
            {
                await RunNextAsync();
            }
        }
    }
}
