using Lumyte.Graphics.Drawing2D;
using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Exercises asynchronous drawing publication with a manually pumped resource executor.</summary>
public sealed partial class MapDrawingContentTests
{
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
