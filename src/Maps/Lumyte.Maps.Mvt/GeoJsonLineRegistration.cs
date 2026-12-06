using System.Security.Cryptography;
using Lumyte.Resources;

namespace Lumyte.Maps.Mvt;

/// <summary>Explicit immutable in-memory GeoJSON lineMetrics registration; owns one bounded input copy and no workers.</summary>
public sealed class GeoJsonLineRegistration
{
    /// <summary>Exact limited world-line schema, not the general MVT application schema.</summary>
    public const string SchemaId = MapLineMetrics.PreparedGeoJsonSchemaId;

    private readonly byte[] _bytes;
    private readonly ResourceKey<MapTileContent> _key;

    /// <summary>Initializes a new instance of the <see cref="GeoJsonLineRegistration"/> class with explicit lineMetrics consent.</summary>
    /// <param name="dataSetId">Nonsecret immutable dataset identity, at most1024 characters.</param>
    /// <param name="contentVersion">Application content policy version, at most1024 characters.</param>
    /// <param name="profile">Input and preparation capacity policy.</param>
    /// <param name="layerName">Explicit prepared layer name, at most1024 characters.</param>
    /// <param name="input">Stable UTF8 during this call; copied after capacity preflight.</param>
    /// <param name="lineMetrics">Must be true; metric-free source behavior is not silently substituted.</param>
    /// <param name="cancellationToken">Stop signal before/after bounded copy and hashing.</param>
    public GeoJsonLineRegistration(string dataSetId, string contentVersion, MapTileLoadProfile profile, string layerName, ReadOnlyMemory<byte> input, bool lineMetrics, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSetId);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(layerName);
        ArgumentNullException.ThrowIfNull(profile);
        cancellationToken.ThrowIfCancellationRequested();
        if (!lineMetrics)
        {
            throw new NotSupportedException("This GeoJSON line source requires explicit lineMetrics:true.");
        }

        if (dataSetId.Length > 1024 || contentVersion.Length > 1024 || layerName.Length > 1024)
        {
            throw new ArgumentException("Registration metadata capacity exceeded.");
        }

        long dom = 512 + (16L * input.Length);
        long retained = (input.Length + 31L) & ~7L;
        if (input.Length > profile.MaxInputBytes || dom > profile.MaxDecodedBytes
            || dom + retained > profile.MaxReservationBytesPerTile)
        {
            throw new InvalidDataException("GeoJSON input/DOM reservation exceeded before copying.");
        }

        DataSetId = dataSetId;
        ContentVersion = contentVersion;
        Profile = profile;
        LayerName = layerName;
        _bytes = input.ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        SourceRevision = Convert.ToHexString(SHA256.HashData(_bytes));
        cancellationToken.ThrowIfCancellationRequested();
        RetainedInputBytes = retained;
        string layerIdentity = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(layerName)));
        Variant = $"geojson-lines-world-v1/{SchemaId}/{profile.Fingerprint}/{layerIdentity}/lineMetrics:true";
        _key = new($"geojson-lines/{Uri.EscapeDataString(dataSetId)}/{Uri.EscapeDataString(contentVersion)}/{profile.Fingerprint}/{layerIdentity}/{SourceRevision}/0/0/0", variant: Variant);
    }

    /// <summary>Gets immutable dataset identity.</summary>
    public string DataSetId { get; }

    /// <summary>Gets immutable application content version.</summary>
    public string ContentVersion { get; }

    /// <summary>Gets the exact shared capacity profile.</summary>
    public MapTileLoadProfile Profile { get; }

    /// <summary>Gets the prepared application layer name.</summary>
    public string LayerName { get; }

    /// <summary>Gets the exact private input SHA256 revision.</summary>
    public string SourceRevision { get; }

    /// <summary>Gets the source decoder/profile/layer/lineMetrics policy identity.</summary>
    public string Variant { get; }

    /// <summary>Gets logical retained input-array bytes; host-owned registration storage is not duplicated per snapshot.</summary>
    public long RetainedInputBytes { get; }

    internal byte[] Bytes => _bytes;

    /// <summary>Creates the exact world-only CPU content key; wrapped world X normalizes to zero.</summary>
    /// <param name="tile">XYZ0/0/0, with wrapped X permitted.</param>
    /// <returns>A content-hash/profile/layer-specific immutable key.</returns>
    public ResourceKey<MapTileContent> GetKey(MapTileId tile)
    {
        tile = tile.Normalize();
        if (tile.Zoom != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tile), "This source is world-tile only.");
        }

        return _key;
    }

    internal bool Contains(ResourceId id) => id == _key.Address.Id;

    internal void Validate(ResourceAddress address)
    {
        if (!Contains(address.Id))
        {
            throw new FileNotFoundException("Content is outside this GeoJSON registration.");
        }

        if (address.Variant != Variant || address.Subresource.Length != 0)
        {
            throw new InvalidOperationException("GeoJSON decoder/profile/layer identity does not match.");
        }
    }
}
