using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Lumyte.Maps.Http;

/// <summary>Bounded TileJSON metadata for finite, scoped HTTP MVT registration outside recording.</summary>
public sealed class MapLibreTileJson
{
    private readonly HttpMvtPolicy _policy;

    private MapLibreTileJson(Uri document, HttpMvtPolicy policy, string[] templates, int minimum, int maximum, string scheme, string attribution, string fingerprint, double[] bounds, MapLibreVectorLayer[] vectorLayers)
    {
        DocumentUri = document;
        _policy = policy;
        Templates = Array.AsReadOnly(templates);
        MinZoom = minimum;
        MaxZoom = maximum;
        Scheme = scheme;
        Attribution = attribution;
        Fingerprint = fingerprint;
        Bounds = Array.AsReadOnly(bounds);
        VectorLayers = Array.AsReadOnly(vectorLayers);
        long bytes = 2048 + (8L * (document.AbsoluteUri.Length + policy.Scope.AbsoluteUri.Length + policy.Identity.Length)) + (2L * (scheme.Length + attribution.Length + fingerprint.Length));
        foreach (string template in templates)
        {
            bytes = checked(bytes + 128 + (2L * template.Length));
        }

        foreach (MapLibreVectorLayer layer in vectorLayers)
        {
            bytes = checked(bytes + 512 + (2L * (layer.Id.Length + layer.Description.Length)));
            foreach ((string name, string type) in layer.Fields)
            {
                bytes = checked(bytes + 128 + (2L * (name.Length + type.Length)));
            }
        }

        RetainedMetadataBytes = bytes;
    }

    /// <summary>Gets a conservative managed metadata/policy residency charge, not exact process or TLS memory.</summary>
    public long RetainedMetadataBytes { get; }

    /// <summary>Gets the scoped document URI for relative template resolution.</summary>
    public Uri DocumentUri { get; }

    /// <summary>Gets copied URL templates.</summary>
    public IReadOnlyList<string> Templates { get; }

    /// <summary>Gets minimum source zoom.</summary>
    public int MinZoom { get; }

    /// <summary>Gets maximum source zoom.</summary>
    public int MaxZoom { get; }

    /// <summary>Gets xyz or tms endpoint row numbering.</summary>
    public string Scheme { get; }

    /// <summary>Gets bounded attribution metadata.</summary>
    public string Attribution { get; }

    /// <summary>Gets the exact manifest content fingerprint.</summary>
    public string Fingerprint { get; }

    /// <summary>Gets west, south, east, north coverage in geographic degrees.</summary>
    public IReadOnlyList<double> Bounds { get; }

    /// <summary>Gets copied optional vector layer schemas; absence does not imply an empty tile.</summary>
    public IReadOnlyList<MapLibreVectorLayer> VectorLayers { get; }

    /// <summary>Parses already acquired TileJSON; does not fetch resources.</summary>
    /// <param name="json">At most 256 KiB characters, depth at most 16.</param>
    /// <param name="documentUri">Manifest URI inside the registered policy scope.</param>
    /// <param name="policy">Existing HTTP origin/directory and resource policy.</param>
    /// <returns>Immutable validated metadata.</returns>
    public static MapLibreTileJson Parse(string json, Uri documentUri, HttpMvtPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(documentUri);
        ArgumentNullException.ThrowIfNull(policy);
        policy.Validate(documentUri);
        if (json.Length > 262144 || documentUri.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("TileJSON character capacity exceeded.");
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement root = document.RootElement;
        string version = root.GetProperty("tilejson").GetString() ?? string.Empty;
        int minimum = root.TryGetProperty("minzoom", out JsonElement min) ? min.GetInt32() : 0;
        int maximum = root.TryGetProperty("maxzoom", out JsonElement max) ? max.GetInt32() : 22;
        string scheme = root.TryGetProperty("scheme", out JsonElement rows) ? rows.GetString() ?? string.Empty : "xyz";
        if (version.Length > 16 || !(version.StartsWith("2.", StringComparison.Ordinal) || version.StartsWith("3.", StringComparison.Ordinal))
            || minimum < 0 || maximum > 22 || minimum > maximum || scheme is not ("xyz" or "tms"))
        {
            throw new NotSupportedException("TileJSON requires version 2/3, zooms within [0,22] and xyz/tms scheme.");
        }

        JsonElement tiles = root.GetProperty("tiles");
        if (tiles.ValueKind != JsonValueKind.Array || tiles.GetArrayLength() is < 1 or > 8)
        {
            throw new ArgumentException("TileJSON requires one to eight templates.");
        }

        string[] templates = tiles.EnumerateArray().Select(value => value.GetString() ?? string.Empty).ToArray();
        foreach (string template in templates)
        {
            if (template.Length > 2048 || !template.Contains("{z}", StringComparison.Ordinal) || !template.Contains("{x}", StringComparison.Ordinal) || !template.Contains("{y}", StringComparison.Ordinal))
            {
                throw new NotSupportedException("Tile templates require bounded z/x/y placeholders.");
            }

            string probe = template.Replace("{z}", "0", StringComparison.Ordinal).Replace("{x}", "0", StringComparison.Ordinal).Replace("{y}", "0", StringComparison.Ordinal);
            if (probe.Contains('{') || probe.Contains('}'))
            {
                throw new NotSupportedException("Unknown tile URL placeholder.");
            }

            var endpoint = new Uri(documentUri, probe);
            if (endpoint.AbsoluteUri.Length > 2048)
            {
                throw new ArgumentException("Resolved template URI exceeds capacity.");
            }

            policy.Validate(endpoint);
        }

        string attribution = root.TryGetProperty("attribution", out JsonElement credit) ? credit.GetString() ?? string.Empty : string.Empty;
        if (attribution.Length > 4096)
        {
            throw new ArgumentException("Attribution capacity exceeded.");
        }

        double[] bounds = [-180, -90, 180, 90];
        if (root.TryGetProperty("bounds", out JsonElement coverage))
        {
            if (coverage.ValueKind != JsonValueKind.Array || coverage.GetArrayLength() != 4)
            {
                throw new ArgumentException("TileJSON bounds require four geographic numbers.");
            }

            bounds = coverage.EnumerateArray().Select(value => value.GetDouble()).ToArray();
            if (bounds.Any(value => !double.IsFinite(value))
                || bounds[0] < -180 || bounds[0] > 180 || bounds[2] < -180 || bounds[2] > 180
                || bounds[1] < -90 || bounds[3] > 90 || bounds[1] >= bounds[3] || bounds[0] == bounds[2])
            {
                throw new ArgumentException("Invalid TileJSON geographic bounds.");
            }
        }

        MapLibreVectorLayer[] layers = [];
        if (root.TryGetProperty("vector_layers", out JsonElement schemas))
        {
            if (schemas.ValueKind != JsonValueKind.Array || schemas.GetArrayLength() > 256)
            {
                throw new ArgumentException("Vector layer schema capacity exceeded.");
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var parsed = new List<MapLibreVectorLayer>();
            foreach (JsonElement schema in schemas.EnumerateArray())
            {
                var layer = MapLibreVectorLayer.Parse(schema, minimum, maximum);
                if (!names.Add(layer.Id))
                {
                    throw new ArgumentException("Duplicate vector layer identity.");
                }

                parsed.Add(layer);
            }

            layers = parsed.ToArray();
        }

        return new(documentUri, policy, templates, minimum, maximum, scheme, attribution, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))), bounds, layers);
    }

    /// <summary>Tests positive-area tile intersection with source coverage, including antimeridian bounds.</summary>
    /// <param name="tile">XYZ identity with wrapping X.</param>
    /// <returns>Whether zoom and geographic coverage intersect the tile.</returns>
    public bool CoversTile(MapTileId tile)
    {
        tile = tile.Normalize();
        if (tile.Zoom < MinZoom || tile.Zoom > MaxZoom)
        {
            return false;
        }

        double count = 1 << tile.Zoom;
        double west = ((tile.X / count) * 360) - 180;
        double east = (((tile.X + 1) / count) * 360) - 180;
        double north = Math.Atan(Math.Sinh(Math.PI * (1 - ((2 * tile.Y) / count)))) * 180 / Math.PI;
        double south = Math.Atan(Math.Sinh(Math.PI * (1 - ((2 * (tile.Y + 1)) / count)))) * 180 / Math.PI;
        bool longitude = Bounds[0] <= Bounds[2]
            ? west < Bounds[2] && east > Bounds[0]
            : east > Bounds[0] || west < Bounds[2];
        return longitude && south < Bounds[3] && north > Bounds[1];
    }

    /// <summary>Expands a normalized XYZ identity with deterministic template selection and TMS conversion.</summary>
    /// <param name="tile">Tile identity; X wraps, invalid Y rejects.</param>
    /// <returns>A query/credential-free scoped endpoint.</returns>
    public Uri GetTileUri(MapTileId tile)
    {
        tile = tile.Normalize();
        if (tile.Zoom < MinZoom || tile.Zoom > MaxZoom)
        {
            throw new ArgumentOutOfRangeException(nameof(tile));
        }

        int row = Scheme == "tms" ? (1 << tile.Zoom) - 1 - tile.Y : tile.Y;
        string expanded = Templates[(tile.Zoom + tile.X + tile.Y) % Templates.Count]
            .Replace("{z}", tile.Zoom.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{x}", tile.X.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{y}", row.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        var uri = new Uri(DocumentUri, expanded);
        if (uri.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("Expanded tile URI exceeds capacity.");
        }

        _policy.Validate(uri);
        return uri;
    }

    /// <summary>Registers only covered candidates, bounding examined inputs even when every tile is excluded.</summary>
    /// <param name="dataSetId">Dataset identity.</param>
    /// <param name="contentVersion">Nonsecret application content version.</param>
    /// <param name="profile">Shared decoder limits.</param>
    /// <param name="tiles">Candidate identities; at most policy.MaxEntries inputs may be examined.</param>
    /// <param name="cancellationToken">Enumeration stop signal.</param>
    /// <returns>A finite registration excluding tiles outside source bounds or zooms.</returns>
    public HttpMvtRegistration CreateCoveredRegistration(string dataSetId, string contentVersion, MapTileLoadProfile profile, IEnumerable<MapTileId> tiles, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        return CreateRegistration(dataSetId, contentVersion, profile, CoveredTiles(), cancellationToken);

        IEnumerable<MapTileId> CoveredTiles()
        {
            int examined = 0;
            using IEnumerator<MapTileId> iterator = tiles.GetEnumerator();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!iterator.MoveNext())
                {
                    yield break;
                }

                if (examined++ >= _policy.MaxEntries)
                {
                    throw new InvalidOperationException("Candidate enumeration capacity exceeded.");
                }

                MapTileId tile = iterator.Current.Normalize();
                if (CoversTile(tile))
                {
                    yield return tile;
                }
            }
        }
    }

    /// <summary>Creates an explicit finite HTTP registration retaining existing transport/decoder limits.</summary>
    /// <param name="dataSetId">Dataset identity.</param>
    /// <param name="contentVersion">Nonsecret content version, at most 256 characters.</param>
    /// <param name="profile">Shared decoder limits.</param>
    /// <param name="tiles">Explicit tile identities, bounded by policy entry capacity.</param>
    /// <param name="cancellationToken">Enumeration stop signal.</param>
    /// <returns>A registration with manifest fingerprint in its content identity.</returns>
    public HttpMvtRegistration CreateRegistration(string dataSetId, string contentVersion, MapTileLoadProfile profile, IEnumerable<MapTileId> tiles, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentVersion);
        ArgumentNullException.ThrowIfNull(tiles);
        ArgumentNullException.ThrowIfNull(profile);
        if (contentVersion.Length > 256)
        {
            throw new ArgumentException("Content version capacity exceeded.");
        }

        var endpoints = new Dictionary<MapTileId, Uri>();
        foreach (MapTileId tile in tiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (endpoints.Count >= _policy.MaxEntries)
            {
                throw new InvalidOperationException("Endpoint registration capacity exceeded.");
            }

            endpoints.Add(tile.Normalize(), GetTileUri(tile));
        }

        cancellationToken.ThrowIfCancellationRequested();
        string version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contentVersion + "|" + Fingerprint)));
        return new(dataSetId, version, profile, _policy, endpoints);
    }
}
