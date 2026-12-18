using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual tangent and normal placement on horizontal, reversed and vertical source lines.</summary>
public sealed partial class MapVisualTests
{
    private sealed class LineOffsetStage(int direction) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            MapPoint[] points = direction switch
            {
                1 => [new(768, 512), new(256, 512)],
                2 => [new(512, 256), new(512, 768)],
                _ => [new(256, 512), new(768, 512)],
            };
            var feature = new MapTileFeature(1, MapGeometryType.LineString, [new(System.Collections.Immutable.ImmutableArray.CreateRange(points), false)], [new("name", "Main")]);
            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
