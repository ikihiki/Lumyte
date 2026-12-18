using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Uses the real shared resource runtime and cooperative job pump, including actual generation cleanup.</summary>
public sealed partial class CooperativeSpatialTests
{
    private static MapCamera Camera(int x, int y)
    {
        double worldY = (y + 0.5) / 4;
        return new(-135 + (90 * x), Math.Atan(Math.Sinh(Math.PI * (1 - (2 * worldY)))) * 180 / Math.PI, 2);
    }

    private sealed class Tiles() : MapTileSet("cooperative", "v1", "test", 2, 2, "handmade", new("cooperative", maxReservationBytesPerTile: 256))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"cooperative/{id.Zoom}/{id.X}/{id.Y}", variant: LoadProfile.Fingerprint);
    }

    private sealed class Stage : IResourceSourceStage<MapTileContent>
    {
        internal int Builds { get; private set; }

        internal int Releases { get; private set; }

        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            Builds++;
            return ValueTask.FromResult(new MapTileContent([], "v1", 128, 256));
        }

        public ValueTask ReleaseAsync(MapTileContent resource)
        {
            Releases++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Source : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>("v1");
    }
}
