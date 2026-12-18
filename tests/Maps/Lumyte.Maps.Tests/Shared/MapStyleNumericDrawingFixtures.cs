using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual decoded wire numeric types and literal styles must produce identical 2D commands.</summary>
public sealed partial class MapVisualTests
{
    private sealed class NumericWireStage(int kind) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromResult(MapNumericWireFixture.Decode(kind));

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
