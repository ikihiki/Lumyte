using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Line text orientation uses native prepared outlines without a second map engine.</summary>
public sealed partial class MapVisualTests
{
    private sealed class OrientationStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([new(512, 256), new(512, 768)], false)], []);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
