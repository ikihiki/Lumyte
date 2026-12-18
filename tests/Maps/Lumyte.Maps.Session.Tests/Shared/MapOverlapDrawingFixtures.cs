using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual symbol collision policies with directed cooperative overlap.</summary>
public sealed partial class MapVisualTests
{
    private sealed class CameraOverlapTiles() : MapTileSet("cartographic-gpu", "v1", "cartographic-gpu", 0, 1, "bounded camera policy fixture", new("cartographic-gpu"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new("cartographic-gpu/tile");
    }

    private sealed class OverlapStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var feature = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [feature])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
