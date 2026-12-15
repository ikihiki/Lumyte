using System.Collections.ObjectModel;
using System.Text.Json;

namespace Lumyte.Maps.Http;

/// <summary>Copied advisory TileJSON source-layer schema, independent of document lifetime.</summary>
public sealed class MapLibreVectorLayer
{
    private MapLibreVectorLayer(string id, string description, int minimum, int maximum, Dictionary<string, string> fields)
    {
        Id = id;
        Description = description;
        MinZoom = minimum;
        MaxZoom = maximum;
        Fields = new ReadOnlyDictionary<string, string>(fields);
    }

    /// <summary>Gets the exact MVT source-layer identity.</summary>
    public string Id { get; }

    /// <summary>Gets the optional bounded description.</summary>
    public string Description { get; }

    /// <summary>Gets the advisory minimum zoom.</summary>
    public int MinZoom { get; }

    /// <summary>Gets the advisory maximum zoom.</summary>
    public int MaxZoom { get; }

    /// <summary>Gets copied field names and advisory String, Number or Boolean types.</summary>
    public IReadOnlyDictionary<string, string> Fields { get; }

    internal static MapLibreVectorLayer Parse(JsonElement schema, int sourceMinimum, int sourceMaximum)
    {
        string id = schema.GetProperty("id").GetString() ?? string.Empty;
        string description = schema.TryGetProperty("description", out JsonElement text) ? text.GetString() ?? string.Empty : string.Empty;
        int minimum = schema.TryGetProperty("minzoom", out JsonElement min) ? min.GetInt32() : sourceMinimum;
        int maximum = schema.TryGetProperty("maxzoom", out JsonElement max) ? max.GetInt32() : sourceMaximum;
        if (string.IsNullOrWhiteSpace(id) || id.Length > 256 || description.Length > 4096 || minimum < 0 || maximum > 22 || minimum > maximum)
        {
            throw new ArgumentException("Invalid bounded vector layer metadata.");
        }

        JsonElement properties = schema.GetProperty("fields");
        if (properties.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Vector layer fields must be an object.");
        }

        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty property in properties.EnumerateObject())
        {
            string type = property.Value.GetString() ?? string.Empty;
            if (fields.Count >= 256 || property.Name.Length is 0 or > 256 || type is not ("String" or "Number" or "Boolean") || !fields.TryAdd(property.Name, type))
            {
                throw new ArgumentException("Invalid bounded vector layer field schema.");
            }
        }

        return new(id, description, minimum, maximum, fields);
    }
}
