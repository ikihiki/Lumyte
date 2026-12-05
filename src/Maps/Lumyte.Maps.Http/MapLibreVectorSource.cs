using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lumyte.Maps.Http;

/// <summary>Bounded selected style-source preparation outside rendering; no implicit resource acquisition.</summary>
public sealed class MapLibreVectorSource
{
    private MapLibreVectorSource(string id, Uri? manifestUri, MapLibreTileJson? inlineManifest)
    {
        Id = id;
        ManifestUri = manifestUri;
        InlineManifest = inlineManifest;
    }

    /// <summary>Gets the exact selected style source identity.</summary>
    public string Id { get; }

    /// <summary>Gets a scoped TileJSON URL, or null for inline templates.</summary>
    public Uri? ManifestUri { get; }

    /// <summary>Gets copied inline TileJSON metadata, or null when acquisition is required.</summary>
    public MapLibreTileJson? InlineManifest { get; }

    /// <summary>Selects one vector source and prepares either a scoped URL or inline manifest.</summary>
    /// <param name="json">Style version8 document, limited to4Mi characters/depth32.</param>
    /// <param name="styleUri">Scoped base URI for relative URLs.</param>
    /// <param name="sourceId">Exact source identity, at most256 characters.</param>
    /// <param name="policy">Resource scope and capacity policy.</param>
    /// <returns>Immutable source descriptor with no retained document.</returns>
    public static MapLibreVectorSource Parse(string json, Uri styleUri, string sourceId, HttpMvtPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(styleUri);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        policy.Validate(styleUri);
        if (json.Length > 4 * 1024 * 1024 || sourceId.Length > 256 || styleUri.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("Style source metadata capacity exceeded.");
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement root = document.RootElement;
        if (root.GetProperty("version").GetInt32() != 8)
        {
            throw new NotSupportedException("Only style version8 is supported.");
        }

        JsonElement sources = root.GetProperty("sources");
        if (sources.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Style sources must be an object.");
        }

        JsonElement source = default;
        int count = 0;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in sources.EnumerateObject())
        {
            if (++count > 256 || property.Name.Length > 256 || !ids.Add(property.Name))
            {
                throw new ArgumentException("Invalid bounded source identities.");
            }

            if (property.Name == sourceId)
            {
                source = property.Value;
            }
        }

        if (source.ValueKind != JsonValueKind.Object || source.GetProperty("type").GetString() != "vector")
        {
            throw new NotSupportedException("Selected source must be a vector object.");
        }

        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in source.EnumerateObject())
        {
            if (!keys.Add(property.Name) || property.Name is not ("type" or "url" or "tiles" or "minzoom" or "maxzoom" or "bounds" or "scheme" or "attribution"))
            {
                throw new NotSupportedException("Duplicate or unsupported vector source property.");
            }
        }

        if (source.TryGetProperty("url", out JsonElement url))
        {
            if (keys.Count != 2)
            {
                throw new NotSupportedException("URL sources cannot override remote manifest properties.");
            }

            string address = url.GetString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(address) || address.Length > 2048)
            {
                throw new ArgumentException("Invalid TileJSON URL.");
            }

            var uri = new Uri(styleUri, address);
            if (uri.AbsoluteUri.Length > 2048)
            {
                throw new ArgumentException("Resolved TileJSON URL exceeds capacity.");
            }

            policy.Validate(uri);
            return new(sourceId, uri, null);
        }

        var manifest = new JsonObject { ["tilejson"] = "3.0.0" };
        foreach (JsonProperty property in source.EnumerateObject())
        {
            if (property.Name != "type")
            {
                manifest.Add(property.Name, JsonNode.Parse(property.Value.GetRawText()));
            }
        }

        return new(sourceId, null, MapLibreTileJson.Parse(manifest.ToJsonString(), styleUri, policy));
    }

    /// <summary>Resolves metadata outside recording, using the existing bounded loader only for URL sources.</summary>
    /// <param name="loader">Caller-owned manifest acquisition owner; never disposed here.</param>
    /// <param name="cancellationToken">Caller stop signal.</param>
    /// <returns>Copied TileJSON metadata usable for finite coverage-aware registration.</returns>
    public Task<MapLibreTileJson> ResolveAsync(HttpTileJsonLoader loader, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(loader);
        cancellationToken.ThrowIfCancellationRequested();
        return InlineManifest is { } manifest ? Task.FromResult(manifest) : loader.LoadAsync(ManifestUri!, cancellationToken);
    }
}
