namespace Lumyte.Maps.Mvt;

/// <summary>Explicit decoder schema; each choice has distinct resource identity.</summary>
public enum MvtSchema
{
    /// <summary>Strict explicit cartographic fixture schema.</summary>
    Fixture,

    /// <summary>Select OpenMapTiles transportation lines/areas and building/water polygons, preserving their names.</summary>
    OpenMapTilesBaseGeometry,

    /// <summary>Select OpenMapTiles base geometry, land cover, parks, waterways, boundaries and named label layers.</summary>
    OpenMapTilesCartography,
}
