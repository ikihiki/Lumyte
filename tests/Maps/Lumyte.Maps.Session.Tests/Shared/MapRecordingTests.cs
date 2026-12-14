using System.Collections.Immutable;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Fixed-set world repetition and shared record/preflight eligibility regressions.</summary>
public sealed partial class MapRecordingTests
{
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
