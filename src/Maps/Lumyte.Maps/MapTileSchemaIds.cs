namespace Lumyte.Maps;

/// <summary>Schema identities shared by tile sets, decode adapters and styles.</summary>
public static class MapTileSchemaIds
{
    /// <summary>The strict explicit cartographic fixture schema.</summary>
    public const string Fixture = "lumyte.roads-buildings-water.v1";

    /// <summary>The explicitly selected OpenMapTiles transportation/building/water subset.</summary>
    public const string OpenMapTilesBaseGeometry = "openmaptiles.base-geometry.v1";

    /// <summary>The explicitly selected OpenMapTiles cartographic geometry and named-label subset.</summary>
    public const string OpenMapTilesCartography = "openmaptiles.cartography.v1";
}
