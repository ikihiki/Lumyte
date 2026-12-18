using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual adaptive round-join geometry through imported MapLibre styles.</summary>
public sealed partial class MapVisualTests
{
    private sealed class RoundLimitStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(384, 448), new(512, 448), new(512, 576)], false)], [new("name", "Round")]);
            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
