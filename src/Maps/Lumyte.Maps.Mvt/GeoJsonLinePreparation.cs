using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Lumyte.Maps.Mvt;

/// <summary>Finite CPU-only GeoJSON line preparation with source-wide metrics, no fetching, clipping or automatic registration.</summary>
public static class GeoJsonLinePreparation
{
    /// <summary>The explicit quantized extent of the single XYZ0/0/0 world tile.</summary>
    public const uint WorldExtent = 1073741824;

    /// <summary>Prepares a FeatureCollection of LineString/MultiLineString into one immutable world layer.</summary>
    /// <param name="input">Stable UTF8 JSON during this call; output retains no input references.</param>
    /// <param name="profile">Input, DOM, decoded, attribute, feature and vertex capacities.</param>
    /// <param name="layerName">Explicit application layer name.</param>
    /// <param name="sourceRevision">Observed immutable source revision.</param>
    /// <param name="cancellationToken">Checked before/after bounded JSON parsing and throughout feature/vertex preparation.</param>
    /// <returns>World-tile CPU content with pre-quantization normalized-Mercator line metrics.</returns>
    public static MapTileContent Parse(ReadOnlyMemory<byte> input, MapTileLoadProfile profile, string layerName, string sourceRevision = "", CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(layerName);
        ArgumentNullException.ThrowIfNull(sourceRevision);
        cancellationToken.ThrowIfCancellationRequested();
        var budget = new DecodeBudget(profile, input.Length);

        // Reserve transient DOM and enumeration overhead before parsing, not after allocating it.
        budget.Charge(512 + (16L * input.Length), false);
        budget.Charge(128 + (2L * (layerName.Length + sourceRevision.Length)));
        try
        {
            using var document = JsonDocument.Parse(input, new JsonDocumentOptions { MaxDepth = 16 });
            cancellationToken.ThrowIfCancellationRequested();
            JsonElement root = document.RootElement;
            Unique(root);
            Require(!root.TryGetProperty("crs", out _), "Only implicit WGS84 coordinates are supported.");
            Require(root.GetProperty("type").GetString() == "FeatureCollection", "Only a FeatureCollection is supported.");
            JsonElement collection = root.GetProperty("features");
            Require(collection.ValueKind == JsonValueKind.Array, "Features must be an array.");
            int count = collection.GetArrayLength();
            budget.Features(count);
            MapTileFeature[] features = budget.Array<MapTileFeature>(count, 8);
            for (int i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                JsonElement feature = collection[i];
                Unique(feature);
                Require(!feature.TryGetProperty("crs", out _), "Only implicit WGS84 coordinates are supported.");
                Require(feature.GetProperty("type").GetString() == "Feature", "Expected a GeoJSON Feature.");
                ulong? id = null;
                if (feature.TryGetProperty("id", out JsonElement identifier))
                {
                    Require(identifier.ValueKind == JsonValueKind.Number && identifier.TryGetUInt64(out _), "Only unsigned integer feature IDs are supported.");
                    id = identifier.GetUInt64();
                }

                JsonElement geometry = feature.GetProperty("geometry");
                Unique(geometry);
                Require(!geometry.TryGetProperty("crs", out _), "Only implicit WGS84 coordinates are supported.");
                string? type = geometry.GetProperty("type").GetString();
                Require(type is "LineString" or "MultiLineString", "Only line geometry is supported.");
                JsonElement coordinates = geometry.GetProperty("coordinates");
                Require(coordinates.ValueKind == JsonValueKind.Array, "Coordinates must be an array.");
                int paths = type == "LineString" ? 1 : coordinates.GetArrayLength();
                Require(paths > 0, "Line collections must not be empty.");
                MapTilePath[] prepared = budget.Array<MapTilePath>(paths, 8);
                for (int path = 0; path < paths; path++)
                {
                    prepared[path] = Line(type == "LineString" ? coordinates : coordinates[path], budget, cancellationToken);
                }

                budget.Charge(96);
                features[i] = new(id, MapGeometryType.LineString, ImmutableCollectionsMarshal.AsImmutableArray(prepared), Attributes(feature, budget, cancellationToken));
            }

            budget.Charge(128);
            cancellationToken.ThrowIfCancellationRequested();
            return new([new(layerName, WorldExtent, ImmutableCollectionsMarshal.AsImmutableArray(features))], sourceRevision, budget.Retained, checked(input.Length + budget.Total));
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException or ArgumentOutOfRangeException)
        {
            throw new InvalidDataException("Malformed or unsupported bounded GeoJSON line input.", error);
        }
    }

    private static MapTilePath Line(JsonElement coordinates, DecodeBudget budget, CancellationToken stop)
    {
        Require(coordinates.ValueKind == JsonValueKind.Array, "Line coordinates must be an array.");
        int count = coordinates.GetArrayLength();
        Require(count is >= 2 and <= 1025, "Each source line component requires2..1025 coordinates.");
        budget.Vertices(count);
        MapPoint[] points = budget.Array<MapPoint>(count, 8);
        double[] distances = budget.Array<double>(count, 8, false);
        int used = 0;
        double previousX = 0, previousY = 0, previousLongitude = 0, total = 0;
        for (int i = 0; i < count; i++)
        {
            stop.ThrowIfCancellationRequested();
            JsonElement position = coordinates[i];
            Require(position.ValueKind == JsonValueKind.Array && position.GetArrayLength() == 2, "Only two-dimensional positions are supported.");
            double longitude = position[0].GetDouble(), latitude = position[1].GetDouble();
            Require(double.IsFinite(longitude) && double.IsFinite(latitude) && longitude is >= -180 and <= 180 && Math.Abs(latitude) <= 85.0511287798066, "Position outside the supported Mercator domain.");
            double x = (longitude + 180) / 360;
            double sine = Math.Sin(latitude * Math.PI / 180);
            double y = Math.Clamp(0.5 - (Math.Log((1 + sine) / (1 - sine)) / (4 * Math.PI)), 0, 1);
            var point = new MapPoint((int)Math.Round(x * WorldExtent), (int)Math.Round(y * WorldExtent));
            if (used > 0)
            {
                Require(Math.Abs(longitude - previousLongitude) <= 180, "Antimeridian edges require explicit splitting.");
                double dx = x - previousX, dy = y - previousY;
                double length = Math.Sqrt((dx * dx) + (dy * dy));
                if (length == 0)
                {
                    continue;
                }

                Require(point != points[used - 1], "Nonzero edge is below world-tile quantization.");
                total += length;
            }

            points[used] = point;
            distances[used++] = total;
            previousX = x;
            previousY = y;
            previousLongitude = longitude;
        }

        Require(used >= 2 && total > 0, "Degenerate line component.");
        for (int i = 0; i < used; i++)
        {
            distances[i] /= total;
        }

        // Snapshot arrays and ReadOnlyCollection wrapper are charged before their allocation.
        budget.Charge(160 + (24L * used));
        var metrics = new MapLineMetrics(distances.AsSpan(0, used), total);
        MapPoint[] snapshot = points.AsSpan(0, used).ToArray();
        return new(ImmutableCollectionsMarshal.AsImmutableArray(snapshot), false) { LineMetrics = metrics };
    }

    private static ImmutableArray<MapTileAttribute> Attributes(JsonElement feature, DecodeBudget budget, CancellationToken stop)
    {
        if (!feature.TryGetProperty("properties", out JsonElement properties) || properties.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        Unique(properties);
        int count = properties.GetPropertyCount();
        MapTileAttribute[] values = budget.Array<MapTileAttribute>(count, 16);
        int index = 0;
        foreach (JsonProperty property in properties.EnumerateObject())
        {
            stop.ThrowIfCancellationRequested();
            string name = property.Name;
            budget.Attributes(Encoding.UTF8.GetByteCount(name));
            budget.Charge(80 + (2L * name.Length));
            object value;
            switch (property.Value.ValueKind)
            {
                case JsonValueKind.String:
                    string text = property.Value.GetString()!;
                    budget.Attributes(Encoding.UTF8.GetByteCount(text));
                    budget.Charge(32 + (2L * text.Length));
                    value = text;
                    break;
                case JsonValueKind.True:
                case JsonValueKind.False:
                    value = property.Value.GetBoolean();
                    break;
                case JsonValueKind.Number:
                    if (property.Value.TryGetInt64(out long signed))
                    {
                        value = signed;
                    }
                    else if (property.Value.TryGetUInt64(out ulong unsigned))
                    {
                        value = unsigned;
                    }
                    else
                    {
                        value = property.Value.GetDouble();
                    }

                    Require(value is not double number || double.IsFinite(number), "Nonfinite numeric attribute.");
                    break;
                default:
                    throw new InvalidDataException("Only nonnull scalar properties are supported.");
            }

            values[index++] = new(name, value);
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(values);
    }

    private static void Unique(JsonElement value)
    {
        Require(value.ValueKind == JsonValueKind.Object, "Expected an object.");
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in value.EnumerateObject())
        {
            Require(names.Add(property.Name), "Duplicate object member.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidDataException(message);
        }
    }
}
