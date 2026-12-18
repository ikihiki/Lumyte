using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual camera line layout changes using prepared outlines and bounded source geometry.</summary>
public sealed partial class MapVisualTests
{
    private sealed class LinePolicyStage(int profile) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            MapPoint[] points = profile == 2 ? [new(256, 256), new(512, 512), new(768, 256)] : [new(768, 512), new(256, 512)];
            var feature = new MapTileFeature(1, MapGeometryType.LineString, [new(System.Collections.Immutable.ImmutableArray.CreateRange(points), false)], []);
            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
