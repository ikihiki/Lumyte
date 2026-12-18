using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual native hard/integrated path masks preserve paint filtering, holes and retained state.</summary>
public sealed partial class MapVisualTests
{
    private sealed class AntialiasStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, MapGeometryType.Polygon, [new([new(320, 480), new(481, 480), new(320, 641)], false), new([new(380, 524), new(380, 544), new(400, 544), new(400, 524)], true)], [new("name", "Land")]);
            return ValueTask.FromResult(new MapTileContent([new("land", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
