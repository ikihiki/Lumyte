namespace Lumyte.Maps.Mvt;

/// <summary>Explicit decoder schema; each choice has distinct resource identity.</summary>
public enum MvtSchema
{
    /// <summary>Strict hand-authored roads/buildings/water schema.</summary>
    Fixture,

    /// <summary>Select OpenMapTiles transportation lines/areas and building/water polygons, preserving their names.</summary>
    OpenMapTilesBaseGeometry,
}
