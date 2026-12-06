using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lumyte.Maps.Mvt;

/// <summary>Atomic bounded binding of one inline GeoJSON lineMetrics style source to its immutable source and native style.</summary>
public sealed class GeoJsonLineStylePreparation
{
    private const string PreparedLayer = "geojson-lines";

    private GeoJsonLineStylePreparation(GeoJsonLineRegistration registration, GeoJsonLineTileSet tiles, MapStyle style, long peak)
    {
        Registration = registration;
        Tiles = tiles;
        Style = style;
        PeakPreparationBytes = peak;
    }

    /// <summary>Gets the exact host-owned registration for GeoJsonLineSource/GeoJsonLineResourceStage.</summary>
    public GeoJsonLineRegistration Registration { get; }

    /// <summary>Gets the world-only or explicitly finite tiled set bound to the returned style.</summary>
    public GeoJsonLineTileSet Tiles { get; }

    /// <summary>Gets the imported painter-order style, requiring no caller source-layer synthesis.</summary>
    public MapStyle Style { get; }

    /// <summary>Gets conservative cumulative style/source preparation charges, not CLR RSS or future decode residency.</summary>
    public long PeakPreparationBytes { get; }

    /// <summary>Validates and binds a single inline FeatureCollection source before exposing any result.</summary>
    /// <param name="json">Stable style JSON, at most4MiB characters and depth32.</param>
    /// <param name="sourceId">The only declared source to bind.</param>
    /// <param name="dataSetId">Host dataset identity.</param>
    /// <param name="contentVersion">Host content policy version; style revision additionally includes the exact document SHA256.</param>
    /// <param name="profile">Shared input/preparation/resource decoder capacity policy.</param>
    /// <param name="fallbackAttribution">Required if the source omits attribution.</param>
    /// <param name="cancellationToken">Checked around bounded parses and throughout validation/binding loops.</param>
    /// <param name="tilePolicy">Optional immutable finite single-zoom clip/buffer universe; null keeps world-only preparation.</param>
    /// <returns>One coherent style/source registration/tile-set snapshot; no manager, worker, upload or network activity.</returns>
    public static GeoJsonLineStylePreparation Create(string json, string sourceId, string dataSetId, string contentVersion, MapTileLoadProfile profile, string fallbackAttribution, CancellationToken cancellationToken = default, GeoJsonLineTilePolicy? tilePolicy = null)
        => CreateCore(json, sourceId, dataSetId, contentVersion, profile, fallbackAttribution, null, cancellationToken, tilePolicy);

    /// <summary>Binds inline source, finite tile policy and prepared image patterns atomically without resource acquisition.</summary>
    /// <param name="json">Bounded original style document with inline GeoJSON data.</param>
    /// <param name="sourceId">Only declared source.</param>
    /// <param name="dataSetId">Host dataset identity.</param>
    /// <param name="contentVersion">Host policy revision including the prepared catalog revision.</param>
    /// <param name="profile">Cumulative CPU preparation and source decode capacity policy.</param>
    /// <param name="fallbackAttribution">Attribution if omitted by the source.</param>
    /// <param name="rasters">At most4096 immutable borrowed sprites; atlas owners must outlive every consuming submission.</param>
    /// <param name="cancellationToken">Checked throughout source and catalog preparation.</param>
    /// <param name="tilePolicy">Optional immutable finite single-zoom tile universe.</param>
    /// <returns>A complete source/style binding; no manager, upload, texture ownership or network activity.</returns>
    public static GeoJsonLineStylePreparation CreateWithRasterIcons(string json, string sourceId, string dataSetId, string contentVersion, MapTileLoadProfile profile, string fallbackAttribution, IReadOnlyDictionary<string, MapPreparedSprite> rasters, CancellationToken cancellationToken = default, GeoJsonLineTilePolicy? tilePolicy = null)
    {
        ArgumentNullException.ThrowIfNull(rasters);
        return CreateCore(json, sourceId, dataSetId, contentVersion, profile, fallbackAttribution, rasters, cancellationToken, tilePolicy);
    }

    private static GeoJsonLineStylePreparation CreateCore(string json, string sourceId, string dataSetId, string contentVersion, MapTileLoadProfile profile, string fallbackAttribution, IReadOnlyDictionary<string, MapPreparedSprite>? rasters, CancellationToken cancellationToken, GeoJsonLineTilePolicy? tilePolicy)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSetId);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentVersion);
        ArgumentNullException.ThrowIfNull(fallbackAttribution);
        cancellationToken.ThrowIfCancellationRequested();
        if (json.Length > 4 * 1024 * 1024 || sourceId.Length > 1024 || dataSetId.Length > 1024 || contentVersion.Length > 1024 || fallbackAttribution.Length > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(json));
        }

        int inputBytes = Encoding.UTF8.GetByteCount(json);
        var budget = new DecodeBudget(profile, inputBytes);
        Dictionary<string, MapPreparedSprite>? snapshot = null;
        long catalogBytes = 0;
        if (rasters is not null)
        {
            if (rasters.Count > 4096)
            {
                throw new ArgumentOutOfRangeException(nameof(rasters));
            }

            budget.Charge(256, false);
            snapshot = new(StringComparer.Ordinal);
            foreach ((string name, MapPreparedSprite sprite) in rasters)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ArgumentNullException.ThrowIfNull(sprite);
                if (snapshot.Count >= 4096 || name.Length is 0 or > 513)
                {
                    throw new ArgumentException("Prepared catalog names or count exceed capacity.", nameof(rasters));
                }

                // Borrow descriptors only. Host texture bytes and submission leases remain separately owned.
                long entryBytes = 256 + (4L * name.Length);
                budget.Charge(entryBytes, false);
                catalogBytes += entryBytes;
                snapshot.Add(name, sprite);
            }
        }

        // Includes style DOM/JsonNode copies, normalized text, model closures, source serialization/copies
        // and temporary metadata. Source decoder allocations have a separate remaining-capacity budget.
        budget.Charge(8192 + (64L * json.Length) + (32L * (sourceId.Length + dataSetId.Length + contentVersion.Length + fallbackAttribution.Length)), false);
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            cancellationToken.ThrowIfCancellationRequested();
            Unique(document.RootElement, cancellationToken);
            JsonElement sources = document.RootElement.GetProperty("sources");
            if (sources.ValueKind != JsonValueKind.Object || sources.GetPropertyCount() != 1 || !sources.TryGetProperty(sourceId, out JsonElement source))
            {
                throw new NotSupportedException("Exactly one selected GeoJSON source is required.");
            }

            foreach (JsonProperty property in source.EnumerateObject())
            {
                if (property.Name is not ("type" or "data" or "lineMetrics" or "attribution"))
                {
                    throw new NotSupportedException("Unsupported GeoJSON source setting: " + property.Name);
                }
            }

            if (source.GetProperty("type").GetString() != "geojson" || !source.TryGetProperty("lineMetrics", out JsonElement metrics) || metrics.ValueKind != JsonValueKind.True)
            {
                throw new NotSupportedException("The bound source must declare type:geojson and lineMetrics:true.");
            }

            JsonElement data = source.GetProperty("data");
            if (data.ValueKind != JsonValueKind.Object)
            {
                throw new NotSupportedException("Only inline GeoJSON is supported; source URLs are never fetched.");
            }

            string raw = data.GetRawText();
            int dataBytes = Encoding.UTF8.GetByteCount(raw);
            if (dataBytes > profile.MaxInputBytes)
            {
                throw new InvalidDataException("Inline GeoJSON input capacity exceeded.");
            }

            byte[] bytes = Encoding.UTF8.GetBytes(raw);
            budget.Charge(tilePolicy?.AddressBytes(dataSetId, contentVersion) ?? 0, false);
            foreach (MapTileId tile in tilePolicy?.Tiles ?? [new(0, 0, 0)])
            {
                cancellationToken.ThrowIfCancellationRequested();
                int decodedRemaining = checked((int)(profile.MaxDecodedBytes - budget.Total - dataBytes));
                long reservationRemaining = profile.MaxReservationBytesPerTile - inputBytes - budget.Total;
                if (decodedRemaining <= 0 || reservationRemaining <= 0)
                {
                    throw new InvalidDataException("No remaining source preparation capacity.");
                }

                var validation = new MapTileLoadProfile(profile.Id + "/style-validation", profile.MaxInputBytes, decodedRemaining, profile.MaxAttributeBytes, profile.MaxFeatures, profile.MaxVertices, reservationRemaining);
                MapTileContent validated = tilePolicy is null
                    ? GeoJsonLinePreparation.Parse(bytes, validation, PreparedLayer, cancellationToken: cancellationToken)
                    : GeoJsonLineTilePreparation.Parse(bytes, tile, validation, PreparedLayer, buffer: tilePolicy.Buffer, cancellationToken: cancellationToken);
                budget.Charge(validated.PeakBuildBytes, false);
            }

            string attribution = source.TryGetProperty("attribution", out JsonElement credit) ? credit.GetString()! : fallbackAttribution;
            var registration = new GeoJsonLineRegistration(dataSetId, contentVersion, profile, PreparedLayer, bytes, true, cancellationToken, tilePolicy);
            var tiles = new GeoJsonLineTileSet(registration, attribution);
            JsonObject normalized = JsonNode.Parse(json)!.AsObject();
            JsonArray layers = normalized["layers"]!.AsArray();
            if (layers.Count > 4096)
            {
                throw new NotSupportedException("At most4096 style layers are supported.");
            }

            foreach (JsonNode? item in layers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                JsonObject layer = item!.AsObject();
                if (layer["type"]?.GetValue<string>() == "background")
                {
                    continue;
                }

                if (layer["source"]?.GetValue<string>() != sourceId || layer.ContainsKey("source-layer"))
                {
                    throw new NotSupportedException("GeoJSON layers must bind the selected source without source-layer.");
                }

                if (layer["paint"] is JsonObject properties && properties.ContainsKey("line-gradient"))
                {
                    // Cumulative bounded sampler work/strings/boxed values, before native style construction.
                    budget.Charge(4194304, false);
                }

                if (snapshot is not null)
                {
                    // Native importer can copy a catalog per pass; reserve before constructing any style.
                    budget.Charge(256 + catalogBytes, false);
                }

                layer["source-layer"] = PreparedLayer;
            }

            // The original source is fully validated above. This private lowering reuses the existing
            // strict native layer importer; no normalized document or fake vector source is exposed.
            normalized["sources"]![sourceId] = new JsonObject { ["type"] = "vector" };
            string styleRevision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
            cancellationToken.ThrowIfCancellationRequested();
            MapStyle style = MapLibreStyle.ParsePreparedGeoJsonLineMetrics(normalized.ToJsonString(), contentVersion + "/" + styleRevision, sourceId, snapshot);
            cancellationToken.ThrowIfCancellationRequested();
            return new(registration, tiles, style, checked(inputBytes + budget.Total));
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            throw new InvalidDataException("Malformed bounded GeoJSON style source.", error);
        }
    }

    private static void Unique(JsonElement value, CancellationToken stop)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                stop.ThrowIfCancellationRequested();
                if (!names.Add(property.Name))
                {
                    throw new InvalidDataException("Duplicate style/source object member.");
                }

                Unique(property.Value, stop);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in value.EnumerateArray())
            {
                stop.ThrowIfCancellationRequested();
                Unique(item, stop);
            }
        }
    }
}
