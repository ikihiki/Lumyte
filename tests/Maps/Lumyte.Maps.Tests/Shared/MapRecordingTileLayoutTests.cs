using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks the shared camera, source demand and command preparation layout.</summary>
public sealed partial class MapRecordingTests
{
    private sealed class FailedTileStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
            => ValueTask.FromException<MapTileContent>(new InvalidDataException("Missing tile."));

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
