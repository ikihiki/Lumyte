using Lumyte.Resources;

namespace Lumyte.Maps.Mvt;

/// <summary>Explicit finite GeoJSON line source for existing Session admission, retirement and stop contracts.</summary>
public sealed class GeoJsonLineTileSet : MapTileSet
{
    /// <summary>Initializes a new instance of the <see cref="GeoJsonLineTileSet"/> class.</summary>
    /// <param name="registration">Immutable lineMetrics registration shared with source/stage.</param>
    /// <param name="attribution">Explicit nonempty attribution, at most4096 characters.</param>
    public GeoJsonLineTileSet(GeoJsonLineRegistration registration, string attribution)
        : base((registration ?? throw new ArgumentNullException(nameof(registration))).DataSetId, registration.ContentVersion, GeoJsonLineRegistration.SchemaId, registration.TilePolicy?.Zoom ?? 0, registration.TilePolicy?.Zoom ?? 0, attribution, registration.Profile)
    {
        if (attribution.Length > 4096)
        {
            throw new ArgumentException("Attribution capacity exceeded.", nameof(attribution));
        }

        Registration = registration;
    }

    /// <summary>Gets the exact immutable shared source registration; this tile set owns no worker or manager.</summary>
    public GeoJsonLineRegistration Registration { get; }

    /// <inheritdoc />
    public override ResourceKey<MapTileContent> GetKey(MapTileId id) => Registration.GetKey(id);

    /// <inheritdoc />
    public override bool CoversTile(MapTileId id) => Registration.Covers(id);

    /// <inheritdoc />
    public override string? GetExpectedSourceRevision(MapTileId id)
    {
        _ = GetKey(id);
        return Registration.SourceRevision;
    }
}
