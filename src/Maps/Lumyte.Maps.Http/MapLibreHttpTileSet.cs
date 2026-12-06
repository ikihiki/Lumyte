using Lumyte.Maps.Mvt;
using Lumyte.Resources;

namespace Lumyte.Maps.Http;

/// <summary>Finite coverage-filtered TileJSON registration bridge to the existing single-source session.</summary>
public sealed class MapLibreHttpTileSet : MapTileSet
{
    private readonly MapLibreTileJson _manifest;

    private MapLibreHttpTileSet(MapLibreTileJson manifest, HttpMvtRegistration registration, string attribution)
        : base(registration.DataSetId, registration.ContentVersion, MvtDecoder.SchemaId, manifest.MinZoom, manifest.MaxZoom, attribution, registration.Mvt.Profile)
    {
        _manifest = manifest;
        Registration = registration;
    }

    /// <summary>Gets the exact shared source/stage registration; this tile set owns no network lifetime.</summary>
    public HttpMvtRegistration Registration { get; }

    /// <summary>Gets explicit fixed-session demand, copied and normalized by the registration.</summary>
    public IReadOnlyList<MapTileId> TileIds => Registration.TileIds;

    /// <summary>Prepares a session tile set outside recording, without opening HTTP or allocating a manager.</summary>
    /// <param name="manifest">Prepared TileJSON metadata.</param>
    /// <param name="dataSetId">Application dataset identity.</param>
    /// <param name="contentVersion">Nonsecret application content version.</param>
    /// <param name="profile">Decoder and reservation limits.</param>
    /// <param name="candidates">Finite candidates, bounded including coverage exclusions.</param>
    /// <param name="fallbackAttribution">Required nonempty attribution if the manifest omits it.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>A tile set sharing exact keys with its HTTP source and decoder stage.</returns>
    public static MapLibreHttpTileSet Create(MapLibreTileJson manifest, string dataSetId, string contentVersion, MapTileLoadProfile profile, IEnumerable<MapTileId> candidates, string fallbackAttribution, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        string attribution = string.IsNullOrWhiteSpace(manifest.Attribution) ? fallbackAttribution : manifest.Attribution;
        ArgumentException.ThrowIfNullOrWhiteSpace(attribution);
        if (attribution.Length > 4096)
        {
            throw new ArgumentException("Attribution capacity exceeded.", nameof(fallbackAttribution));
        }

        HttpMvtRegistration registration = manifest.CreateCoveredRegistration(dataSetId, contentVersion, profile, candidates, cancellationToken);
        return new(manifest, registration, attribution);
    }

    /// <inheritdoc />
    public override bool CoversTile(MapTileId id) => _manifest.CoversTile(id);

    /// <inheritdoc />
    public override ResourceKey<MapTileContent> GetKey(MapTileId id)
    {
        id = id.Normalize();
        if (id.Zoom < MinZoom || id.Zoom > MaxZoom)
        {
            throw new ArgumentOutOfRangeException(nameof(id));
        }

        ResourceKey<MapTileContent> key = Registration.GetKey(id);
        Registration.Mvt.Validate(key.Address.Id);
        return key;
    }
}
