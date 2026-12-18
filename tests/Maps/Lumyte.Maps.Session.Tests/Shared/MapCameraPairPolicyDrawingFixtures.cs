using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Real camera source-edge and optional-member decisions through native Fake2D drawing.</summary>
public sealed partial class MapVisualTests
{
    private sealed class PairPolicyStage(bool edge) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(edge ? 992 : 512, 512)], false)], []);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
