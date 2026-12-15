using System.Security.Cryptography;
using Lumyte.Resources;

namespace Lumyte.Maps.Mvt;

/// <summary>Explicit immutable in-memory GeoJSON lineMetrics registration; owns one bounded input copy and no workers.</summary>
public sealed class GeoJsonLineRegistration
{
    /// <summary>Exact prepared-source line schema, not the general MVT application schema.</summary>
    public const string SchemaId = MapLineMetrics.PreparedGeoJsonSchemaId;

    private readonly byte[] _bytes;
    private readonly ResourceKey<MapTileContent> _key;
    private readonly Dictionary<MapTileId, ResourceKey<MapTileContent>>? _tiles;
    private readonly Dictionary<ResourceId, MapTileId>? _addresses;

    /// <summary>Initializes a new instance of the <see cref="GeoJsonLineRegistration"/> class with explicit lineMetrics consent.</summary>
    /// <param name="dataSetId">Nonsecret immutable dataset identity, at most1024 characters.</param>
    /// <param name="contentVersion">Application content policy version, at most1024 characters.</param>
    /// <param name="profile">Input and preparation capacity policy.</param>
    /// <param name="layerName">Explicit prepared layer name, at most1024 characters.</param>
    /// <param name="input">Stable UTF8 during this call; copied after capacity preflight.</param>
    /// <param name="lineMetrics">Must be true; metric-free source behavior is not silently substituted.</param>
    /// <param name="cancellationToken">Stop signal before/after bounded copy and hashing.</param>
    /// <param name="tilePolicy">Optional immutable finite clip policy; null preserves the original world-only identity/decoder.</param>
    public GeoJsonLineRegistration(string dataSetId, string contentVersion, MapTileLoadProfile profile, string layerName, ReadOnlyMemory<byte> input, bool lineMetrics, CancellationToken cancellationToken = default, GeoJsonLineTilePolicy? tilePolicy = null)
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

        long addresses = tilePolicy?.AddressBytes(dataSetId, contentVersion) ?? 0;
        long dom = 512 + (16L * input.Length);
        long retained = (input.Length + 31L) & ~7L;
        if (input.Length > profile.MaxInputBytes || dom + addresses > profile.MaxDecodedBytes
            || dom + retained + addresses > profile.MaxReservationBytesPerTile)
        {
            throw new InvalidDataException("GeoJSON input/DOM reservation exceeded before copying.");
        }

        DataSetId = dataSetId;
        ContentVersion = contentVersion;
        Profile = profile;
        LayerName = layerName;
        TilePolicy = tilePolicy;
        RetainedAddressBytes = addresses;
        _bytes = input.ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        SourceRevision = Convert.ToHexString(SHA256.HashData(_bytes));
        cancellationToken.ThrowIfCancellationRequested();
        RetainedInputBytes = retained;
        string layerIdentity = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(layerName)));
        Variant = $"geojson-lines-world-v1/{SchemaId}/{profile.Fingerprint}/{layerIdentity}/lineMetrics:true";
        _key = new($"geojson-lines/{Uri.EscapeDataString(dataSetId)}/{Uri.EscapeDataString(contentVersion)}/{profile.Fingerprint}/{layerIdentity}/{SourceRevision}/0/0/0", variant: Variant);
        if (tilePolicy is not null)
        {
            Variant = $"geojson-lines-tiled-v1/{SchemaId}/{profile.Fingerprint}/{layerIdentity}/{tilePolicy.Fingerprint}/lineMetrics:true";
            _tiles = new(tilePolicy.Tiles.Count);
            _addresses = new(tilePolicy.Tiles.Count);
            foreach (MapTileId tile in tilePolicy.Tiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string address = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"geojson-lines/{Uri.EscapeDataString(dataSetId)}/{Uri.EscapeDataString(contentVersion)}/{profile.Fingerprint}/{layerIdentity}/{SourceRevision}/{tilePolicy.Fingerprint}/{tile.Zoom}/{tile.X}/{tile.Y}");
                var key = new ResourceKey<MapTileContent>(address, variant: Variant);
                _tiles.Add(tile, key);
                _addresses.Add(key.Address.Id, tile);
            }
        }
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

    /// <summary>Gets optional finite tiled policy; null retains the legacy world-only decoder.</summary>
    public GeoJsonLineTilePolicy? TilePolicy { get; }

    /// <summary>Gets conservative host-owned finite-address metadata bytes, separate from input-array charge.</summary>
    public long RetainedAddressBytes { get; }

    internal byte[] Bytes => _bytes;

    /// <summary>Creates the exact registered CPU content key; wrapped X normalizes before finite lookup.</summary>
    /// <param name="tile">Registered XYZ, world-only unless an explicit finite policy was supplied.</param>
    /// <returns>A content-hash/profile/layer-specific immutable key.</returns>
    public ResourceKey<MapTileContent> GetKey(MapTileId tile)
    {
        tile = tile.Normalize();
        if (_tiles is not null)
        {
            return _tiles.TryGetValue(tile, out ResourceKey<MapTileContent> key) ? key
                : throw new FileNotFoundException("Tile is outside the finite GeoJSON universe.");
        }

        if (tile.Zoom != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tile), "This source is world-tile only.");
        }

        return _key;
    }

    internal bool Contains(ResourceId id) => _addresses?.ContainsKey(id) ?? id == _key.Address.Id;

    internal bool Covers(MapTileId tile) => _tiles?.ContainsKey(tile.Normalize()) ?? tile.Normalize().Zoom == 0;

    internal MapTileId GetTile(ResourceAddress address)
    {
        Validate(address);
        return _addresses is null ? new(0, 0, 0) : _addresses[address.Id];
    }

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
