using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual directional and camera collision policy effects without changing symbol ink.</summary>
public sealed partial class MapVisualTests
{
    private sealed class PaddingStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var first = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
            var second = new MapTileFeature(2, MapGeometryType.Point, [new([new(576, 512)], false)], []);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [first, second])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
