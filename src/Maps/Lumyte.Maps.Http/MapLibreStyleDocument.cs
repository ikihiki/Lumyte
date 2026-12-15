using System.Text.Json;

namespace Lumyte.Maps.Http;

/// <summary>Copied bounded version8 style text and scoped resource selection, not a claim of renderer compatibility.</summary>
public sealed class MapLibreStyleDocument
{
    private readonly HttpMvtPolicy _policy;

    private MapLibreStyleDocument(string json, Uri uri, HttpMvtPolicy policy, string[] vectorIds)
    {
        Json = json;
        Uri = uri;
        _policy = policy;
        VectorSourceIds = Array.AsReadOnly(vectorIds);
    }

    /// <summary>Gets the acquired immutable style text; no live response or loader is retained.</summary>
    public string Json { get; }

    /// <summary>Gets the scoped original document URI used for relative resources.</summary>
    public Uri Uri { get; }

    /// <summary>Gets up to256 copied vector source identities in document order.</summary>
    public IReadOnlyList<string> VectorSourceIds { get; }

    /// <summary>Validates bounded document structure without fetching or validating every rendering capability.</summary>
    /// <param name="json">Version8 text, at most4Mi characters/depth32.</param>
    /// <param name="uri">Policy-scoped style URI, at most2048 characters.</param>
    /// <param name="policy">Immutable scope retained for subsequent resource selection.</param>
    /// <param name="cancellationToken">Stop signal checked before parsing and between metadata entries.</param>
    /// <returns>Copied text/identity metadata; caller owns retained snapshot memory.</returns>
    public static MapLibreStyleDocument Parse(string json, Uri uri, HttpMvtPolicy policy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentNullException.ThrowIfNull(policy);
        cancellationToken.ThrowIfCancellationRequested();
        policy.Validate(uri);
        if (json.Length > 4 * 1024 * 1024 || uri.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("Style document capacity exceeded.");
        }

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out JsonElement version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number) || number != 8)
        {
            throw new NotSupportedException("A version8 style object is required.");
        }

        var rootNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in root.EnumerateObject())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (rootNames.Count >= 64 || property.Name.Length > 256 || !rootNames.Add(property.Name))
            {
                throw new ArgumentException("Duplicate or oversized style root metadata.");
            }
        }

        JsonElement sources = root.GetProperty("sources");
        JsonElement layers = root.GetProperty("layers");
        if (sources.ValueKind != JsonValueKind.Object || layers.ValueKind != JsonValueKind.Array || layers.GetArrayLength() > 4096)
        {
            throw new ArgumentException("Bounded source and layer collections are required.");
        }

        var sourceNames = new HashSet<string>(StringComparer.Ordinal);
        var vectors = new List<string>();
        foreach (JsonProperty source in sources.EnumerateObject())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sourceNames.Count >= 256 || source.Name.Length is 0 or > 256 || !sourceNames.Add(source.Name) || source.Value.ValueKind != JsonValueKind.Object || !source.Value.TryGetProperty("type", out JsonElement type) || type.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException("Invalid or duplicate source identity.");
            }

            ValidatePropertyNames(source.Value);
            if (type.GetString() == "vector")
            {
                vectors.Add(source.Name);
            }
        }

        var layerNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement layer in layers.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (layer.ValueKind != JsonValueKind.Object || !layer.TryGetProperty("id", out JsonElement id) || id.ValueKind != JsonValueKind.String || id.GetString() is not { Length: > 0 and <= 256 } name || !layerNames.Add(name))
            {
                throw new ArgumentException("Invalid or duplicate bounded style layer identity.");
            }

            ValidatePropertyNames(layer);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(json, uri, policy, vectors.ToArray());
    }

    /// <summary>Selects scoped vector resource metadata without opening a connection.</summary>
    /// <param name="sourceId">Exact source name from the original document.</param>
    /// <returns>Inline templates or a scoped TileJSON descriptor using the original document base.</returns>
    public MapLibreVectorSource SelectVectorSource(string sourceId) => MapLibreVectorSource.Parse(Json, Uri, sourceId, _policy);

    /// <summary>Selects scoped sprite resource metadata without acquiring or uploading an atlas.</summary>
    /// <param name="pixelRatio">Explicit1x or2x density selection.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>Copied global sprite declarations with their original namespaces.</returns>
    public IReadOnlyList<MapLibreSpriteSource> SelectSprites(int pixelRatio = 1, CancellationToken cancellationToken = default)
        => MapLibreSpriteSource.Parse(Json, Uri, _policy, pixelRatio, cancellationToken);

    /// <summary>Selects a bounded glyph URL template without requesting font data.</summary>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>Original-scope glyph selection, or null if no glyph service is declared.</returns>
    public MapLibreGlyphSource? SelectGlyphs(CancellationToken cancellationToken = default)
        => MapLibreGlyphSource.Parse(Json, Uri, _policy, cancellationToken);

    /// <summary>Resolves an explicit finite vector selection outside recording, without publishing partial metadata.</summary>
    /// <param name="loader">Caller-owned bounded TileJSON transport, never disposed by this operation.</param>
    /// <param name="sourceIds">One to16 unique selected style source ids.</param>
    /// <param name="maxRetainedMetadataBytes">Positive result metadata charge limit; transport/parser scratch remains separately budgeted.</param>
    /// <param name="cancellationToken">Stop signal checked through selection, acquisition and final publication.</param>
    /// <returns>Immutable source metadata with per-operation duplicate-URL reuse and original selected order.</returns>
    public Task<MapLibreResolvedVectorSources> ResolveVectorSourcesAsync(HttpTileJsonLoader loader, IEnumerable<string> sourceIds, long maxRetainedMetadataBytes, CancellationToken cancellationToken = default)
        => MapLibreResolvedVectorSources.ResolveAsync(this, loader, sourceIds, maxRetainedMetadataBytes, cancellationToken);

    internal void ValidateResolvedManifest(MapLibreTileJson manifest)
    {
        _policy.Validate(manifest.DocumentUri);
        foreach (string template in manifest.Templates)
        {
            string probe = template.Replace("{z}", "0", StringComparison.Ordinal).Replace("{x}", "0", StringComparison.Ordinal).Replace("{y}", "0", StringComparison.Ordinal);
            _policy.Validate(new Uri(manifest.DocumentUri, probe));
        }
    }

    private static void ValidatePropertyNames(JsonElement element)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (names.Count >= 64 || property.Name.Length > 256 || !names.Add(property.Name))
            {
                throw new ArgumentException("Duplicate or oversized style entry metadata.");
            }
        }
    }
}
