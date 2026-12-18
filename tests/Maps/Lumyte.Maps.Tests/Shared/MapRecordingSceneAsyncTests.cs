using System.Numerics;
using Lumyte.Execution;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Resources;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks bounded background scene preparation and serialized publication.</summary>
public sealed partial class MapRecordingTests
{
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
        FillPathCommand2D expected = Assert.Single(Record(map).ObservedCommands().OfType<FillPathCommand2D>());
        using DrawingSceneReadLease2D read = drawing.Scene.Borrow();
        Fake2D.SceneEntry entry = Assert.Single(Fake2D.Inspect(read), entry => entry.Visible && entry.LocalGeometryBounds is not null);
        FillPathCommand2D actual = Assert.Single(entry.Content.ObservedCommands().OfType<FillPathCommand2D>());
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
