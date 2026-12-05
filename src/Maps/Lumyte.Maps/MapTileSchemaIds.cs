namespace Lumyte.Maps;

/// <summary>Schema identities shared by tile sets, decode adapters and styles.</summary>
public static class MapTileSchemaIds
{
    /// <summary>The strict hand-authored roads/buildings/water schema.</summary>
    public const string Fixture = "lumyte.roads-buildings-water.v1";

    /// <summary>The explicitly selected OpenMapTiles transportation/building/water subset.</summary>
    public const string OpenMapTilesBaseGeometry = "openmaptiles.base-geometry.v1";
}
