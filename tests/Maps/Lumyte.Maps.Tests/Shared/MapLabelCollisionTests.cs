using System.Collections.Immutable;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks indexed greedy acceptance against an independent ordered rectangle scan.</summary>
public sealed partial class MapLabelCollisionTests
{
    private static DrawList2D Record(MapSession map)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        map.Record(canvas);
        return canvas.End();
    }

    private static MapPoint[] Points()
    {
        var random = new Random(912);
        return new MapPoint[] { new(80, 80), new(90, 80), new(127, 127), new(128, 128) }.Concat(Enumerable.Range(0, 1024).Select(_ => new MapPoint(random.Next(64, 448), random.Next(64, 448)))).ToArray();
    }

    private sealed class Tiles() : MapTileSet("collision", "v1", "collision", 0, 0, "handmade", new("collision"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new("collision/0");
    }

    private sealed class Stage(MapPoint[] points, bool lines = false, bool area = false) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            ImmutableArray<MapTileFeature> features = area ? [new(1, MapGeometryType.Polygon, [new([.. points], false), new([new(128, 128), new(384, 128), new(384, 384), new(128, 384)], true)], [new("name", "A")])]
                : lines ? [new(1, MapGeometryType.LineString, [new([.. points], false)], [new("name", "A")])]
                : points.Select((point, index) => new MapTileFeature((ulong)index, MapGeometryType.Point, [new([point], false)], [new("name", "A")])).ToImmutableArray();
            return ValueTask.FromResult(new MapTileContent([new(area ? "landuse" : lines ? "roads" : "poi", 512, features)], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }

    private sealed class Source : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>("v1");
    }

    private sealed class Runtime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);
    }
}
