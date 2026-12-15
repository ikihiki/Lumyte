using System.Collections.Immutable;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Deterministic retain, reservation and generation ownership checks.</summary>
public sealed partial class SessionTests
{
    private static MapStyle Style() => new("test", "v1", new(0, 0, 0, 1), []);

    private static async Task AdoptAsync(MapSession session)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (session.PublishedTiles == 0)
        {
            session.Advance();
            await Task.Delay(1, deadline.Token);
        }
    }

    private sealed class Tiles() : MapTileSet("tests", "v1", "test", 1, 1, "handmade", new("test"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"test/{id.Zoom}/{id.X}/{id.Y}");
    }

    private sealed class OpenTiles() : MapTileSet("open", "v1", MapTileSchemaIds.OpenMapTilesBaseGeometry, 1, 1, "handmade", new("test"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"open/{id.Zoom}/{id.X}/{id.Y}");
    }

    private sealed class Source : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>("v1");
    }

    private sealed class Stage : IResourceSourceStage<MapTileContent>
    {
        private readonly TaskCompletionSource<MapTileContent> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal int Builds { get; private set; }

        internal int Releases { get; private set; }

        public async ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Builds++;
            return await _completion.Task;
        }

        public ValueTask ReleaseAsync(MapTileContent resource)
        {
            Releases++;
            return ValueTask.CompletedTask;
        }

        internal void CompleteGeometry()
        {
            var polygon = new MapTileFeature(1, MapGeometryType.Polygon, [new([new(0, 0), new(1024, 0), new(1024, 1024), new(0, 1024)], false), new([new(480, 480), new(480, 544), new(544, 544), new(544, 480)], true)], []);
            var road = new MapTileFeature(2, MapGeometryType.LineString, [new([new(-100, 512), new(1124, 512)], false)], []);
            _completion.TrySetResult(new([new("water", 1024, [polygon]), new("roads", 1024, [road])], "v1", 1024, 2048));
        }

        internal void Fail() => _completion.TrySetException(new InvalidDataException("malformed tile"));

        internal void Complete() => _completion.TrySetResult(new(ImmutableArray<MapTileLayer>.Empty, "v1", 128, 256));
    }

    private sealed class Runtime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        internal bool RejectOnce { get; set; }

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            if (RejectOnce)
            {
                RejectOnce = false;
                return ValueTask.FromException(new Lumyte.Execution.ExecutionQueueFullException("test admission full"));
            }

            return context.ExecuteAsync(cancellationToken);
        }

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);
    }

    private sealed class Canvas : DrawingCanvas2D, IDisposable
    {
        public void Dispose()
        {
        }
    }
}
