using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Composite source namespaces share borrowed color/SDF atlases through one consuming submission.</summary>
public sealed partial class MapVisualTests
{
    private sealed class CompositeSpriteStage(MapLibreSourceComposition composition) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var center = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
            var pair = new MapTileFeature(2, MapGeometryType.Point, [new([new(800, 512)], false)], []);
            var a = new MapTileContent([new("poi", 1024, [center])], "v1", 65536, 65536);
            var b = new MapTileContent([new("poi", 1024, [center]), new("labels", 1024, [pair])], "v2", 65536, 65536);
            return ValueTask.FromResult(composition.ComposeTile(new Dictionary<string, MapTileContent> { ["a"] = a, ["ab"] = b }, 1024 * 1024, 1024 * 1024, cancellationToken));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
