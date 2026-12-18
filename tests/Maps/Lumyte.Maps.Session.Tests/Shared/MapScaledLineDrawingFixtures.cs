using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual scaled prepared line text and constant-screen-width vector halos.</summary>
public sealed partial class MapVisualTests
{
    private sealed class ScaledLineStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(256, 512), new(768, 512)], false)], [new("name", "Main")]);
            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
