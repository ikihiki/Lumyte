using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Prepared same-XYZ source composition with collision-free layer namespaces and original style painter order.</summary>
public sealed class MapLibreSourceComposition
{
    private const string UnifiedSource = "$lumyte-composite";
    private readonly HashSet<string> _sources;

    /// <summary>Initializes a new instance of the <see cref="MapLibreSourceComposition"/> class.</summary>
    /// <param name="sourceIds">One to16 unique source identities, each at most256 characters.</param>
    public MapLibreSourceComposition(IEnumerable<string> sourceIds)
    {
        ArgumentNullException.ThrowIfNull(sourceIds);
        var copied = new List<string>();
        _sources = new(StringComparer.Ordinal);
        foreach (string id in sourceIds)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(id);
            if (copied.Count >= 16 || id.Length > 256 || !_sources.Add(id))
            {
                throw new ArgumentException("Invalid bounded composite source identities.");
            }

            copied.Add(id);
        }

        if (copied.Count == 0)
        {
            throw new ArgumentException("At least one source is required.");
        }

        SourceIds = Array.AsReadOnly(copied.ToArray());
    }

    /// <summary>Gets copied source identities in deterministic revision order.</summary>
    public IReadOnlyList<string> SourceIds { get; }

    /// <summary>Compiles all selected source passes in their original interleaved painter order.</summary>
    /// <param name="json">Already acquired bounded v8 style document.</param>
    /// <param name="schemaId">Composite session schema.</param>
    /// <param name="version">Immutable style version.</param>
    /// <param name="icons">Optional immutable prepared icons.</param>
    /// <param name="texts">Optional prepared text catalogs keyed by original layer ID.</param>
    /// <returns>Namespaced immutable style; no network or shaping occurs.</returns>
    public MapStyle ParseStyle(string json, string schemaId, string version, IReadOnlyDictionary<string, TextLayout2D>? icons = null, IReadOnlyDictionary<string, MapLibreTextCatalog>? texts = null)
        => MapLibreStyle.Parse(PrepareStyleJson(json, default), schemaId, version, UnifiedSource, icons, texts);

    /// <summary>Compiles interleaved source passes with one prepared borrowed bitmap/SDF namespace catalog.</summary>
    /// <param name="json">Already acquired bounded version8 style.</param>
    /// <param name="schemaId">Composite application schema.</param>
    /// <param name="version">Immutable composite style revision.</param>
    /// <param name="rasters">Prepared global image namespace; all owners must outlive consuming GPU completion.</param>
    /// <param name="texts">Optional shaped text catalogs keyed by original style layer id, not source namespace.</param>
    /// <param name="cancellationToken">Preparation stop signal; no ownership is transferred on cancellation.</param>
    /// <returns>A copied style retaining original painter order and borrowed image profiles.</returns>
    public MapStyle ParseStyleWithRasterIcons(string json, string schemaId, string version, IReadOnlyDictionary<string, MapPreparedSprite> rasters, IReadOnlyDictionary<string, MapLibreTextCatalog>? texts = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rasters);
        cancellationToken.ThrowIfCancellationRequested();
        string prepared = PrepareStyleJson(json, cancellationToken);
        MapStyle style = MapLibreStyle.ParseWithRasterIcons(prepared, schemaId, version, UnifiedSource, rasters, texts);
        cancellationToken.ThrowIfCancellationRequested();
        return style;
    }

    /// <summary>Combines already decoded immutable source tiles outside recording with explicit aggregate limits.</summary>
    /// <param name="tiles">Exactly one same-XYZ tile per source; empty content explicitly represents absent coverage.</param>
    /// <param name="maxRetainedBytes">Conservative output residency limit including shared source contents.</param>
    /// <param name="maxPeakBytes">Conservative aggregate build limit including source peaks and composition scratch.</param>
    /// <param name="cancellationToken">Stop signal checked before allocation and between sources.</param>
    /// <returns>Immutable qualified layers and ordered revision fingerprint, independent of dictionary mutation.</returns>
    public MapTileContent ComposeTile(IReadOnlyDictionary<string, MapTileContent> tiles, long maxRetainedBytes, long maxPeakBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        cancellationToken.ThrowIfCancellationRequested();
        if (tiles.Count != SourceIds.Count)
        {
            throw new ArgumentException("Exactly one prepared tile per source is required.");
        }

        long retained = 128;
        long peak = 65536;
        int count = 0;
        foreach (string id in SourceIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!tiles.TryGetValue(id, out MapTileContent? tile) || tile is null || tile.RetainedBytes < 0 || tile.PeakBuildBytes < tile.RetainedBytes || tile.SourceRevision.Length is 0 or > 256)
            {
                throw new ArgumentException("Invalid prepared source tile.");
            }

            long wrappers = 0;
            foreach (MapTileLayer layer in tile.Layers)
            {
                if (++count > 4096 || layer.Name.Length is 0 or > 256)
                {
                    throw new ArgumentException("Composite layer metadata capacity exceeded.");
                }

                wrappers = checked(wrappers + 512 + (2L * (id.Length + layer.Name.Length + 16)));
            }

            retained = checked(retained + tile.RetainedBytes + wrappers);
            peak = checked(peak + tile.PeakBuildBytes + wrappers);
            if (retained > maxRetainedBytes || peak > maxPeakBytes)
            {
                throw new InvalidOperationException("Composite tile resource budget exceeded.");
            }
        }

        ImmutableArray<MapTileLayer>.Builder output = ImmutableArray.CreateBuilder<MapTileLayer>(count);
        var identity = new StringBuilder();
        foreach (string id in SourceIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            MapTileContent tile = tiles[id];
            identity.Append(id.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(id)
                .Append(tile.SourceRevision.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(tile.SourceRevision);
            foreach (MapTileLayer layer in tile.Layers)
            {
                output.Add(layer with { Name = QualifiedLayer(id, layer.Name) });
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        string revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToString())));
        return new(output.MoveToImmutable(), revision, retained, peak);
    }

    private string PrepareStyleJson(string json, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > 4 * 1024 * 1024)
        {
            throw new ArgumentException("Composite style capacity exceeded.");
        }

        JsonObject root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = 32 }) as JsonObject ?? throw new ArgumentException("Style must be an object.");
        JsonObject sources = root["sources"] as JsonObject ?? throw new ArgumentException("Style requires sources.");
        foreach (string id in SourceIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sources[id]?["type"]?.GetValue<string>() != "vector")
            {
                throw new NotSupportedException("Every composed source must be vector.");
            }
        }

        JsonArray layers = root["layers"] as JsonArray ?? throw new ArgumentException("Style requires layers.");
        if (layers.Count > 4096)
        {
            throw new ArgumentException("Composite style layer capacity exceeded.");
        }

        foreach (JsonNode? node in layers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            JsonObject layer = node as JsonObject ?? throw new ArgumentException("Style layer must be an object.");
            if (layer["type"]?.GetValue<string>() == "background")
            {
                continue;
            }

            string source = layer["source"]?.GetValue<string>() ?? string.Empty;
            string name = layer["source-layer"]?.GetValue<string>() ?? string.Empty;
            layer["source-layer"] = QualifiedLayer(source, name);
            layer["source"] = UnifiedSource;
        }

        root["sources"] = new JsonObject { [UnifiedSource] = new JsonObject { ["type"] = "vector" } };
        cancellationToken.ThrowIfCancellationRequested();
        return root.ToJsonString();
    }

    private string QualifiedLayer(string source, string layer)
    {
        if (!_sources.Contains(source) || string.IsNullOrWhiteSpace(layer) || layer.Length > 256)
        {
            throw new ArgumentException("Unknown source or invalid bounded source-layer.");
        }

        return source.Length.ToString(CultureInfo.InvariantCulture) + ":" + source + layer;
    }
}
