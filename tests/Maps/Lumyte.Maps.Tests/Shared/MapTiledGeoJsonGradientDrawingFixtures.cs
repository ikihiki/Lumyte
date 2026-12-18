using Lumyte.Maps.Mvt;
using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared GeoJSON gradients connect source fractions to native paint and ordinary Session ownership.</summary>
public sealed partial class MapVisualTests
{
    private sealed class GradientWorldReferenceTiles(GeoJsonLineRegistration registration)
        : MapTileSet(registration.DataSetId, registration.ContentVersion, GeoJsonLineRegistration.SchemaId, 0, 1, "world reference", registration.Profile)
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => registration.GetKey(id);

        public override bool CoversTile(MapTileId id) => id.Normalize().Zoom == 0;

        public override string? GetExpectedSourceRevision(MapTileId id)
        {
            _ = GetKey(id);
            return registration.SourceRevision;
        }
    }
}
