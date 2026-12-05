using System.Globalization;
using System.Text.Json;

namespace Lumyte.Maps;

internal static class MapLibreStyleFilter
{
    internal static Func<MapTileFeature, bool> Compile(JsonElement filter)
    {
        if (filter.ValueKind != JsonValueKind.Array || filter.GetArrayLength() < 1)
        {
            throw new NotSupportedException("Expected a legacy MapLibre filter array.");
        }

        string? op = filter[0].GetString();
        JsonElement[] args = filter.EnumerateArray().Skip(1).ToArray();
        if (op is "all" or "any" or "none")
        {
            Func<MapTileFeature, bool>[] children = args.Select(Compile).ToArray();
            return feature => op == "all" ? children.All(child => child(feature))
                : op == "any" ? children.Any(child => child(feature)) : !children.Any(child => child(feature));
        }

        if (args.Length < 1 || args[0].ValueKind != JsonValueKind.String)
        {
            throw new NotSupportedException("Only legacy property filters are supported, not expressions.");
        }

        string key = args[0].GetString()!;
        if (key.StartsWith('$') && key != "$type")
        {
            throw new NotSupportedException("Only $type is supported among special filter keys.");
        }

        object[] values = args.Skip(1).Select(Scalar).ToArray();
        if ((op is "has" or "!has" && values.Length != 0)
            || (op is "==" or "!=" && values.Length != 1)
            || op is not ("has" or "!has" or "==" or "!=" or "in" or "!in"))
        {
            throw new NotSupportedException($"Unsupported filter operator or arity: {op}.");
        }

        return feature =>
        {
            object? actual = key == "$type" ? feature.GeometryType switch
            {
                MapGeometryType.Point => "Point",
                MapGeometryType.LineString => "LineString",
                _ => "Polygon",
            } : null;
            foreach (MapTileAttribute attribute in feature.Attributes)
            {
                if (key == attribute.Name)
                {
                    actual = attribute.Value;
                    break;
                }
            }

            bool equal = actual is not null && values.Any(value => Equal(actual, value));
            return op switch
            {
                "has" => actual is not null,
                "!has" => actual is null,
                "==" or "in" => equal,
                _ => !equal,
            };
        };
    }

    private static object Scalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Number => value.GetDecimal(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new NotSupportedException("Filter values must be scalar strings, numbers or booleans."),
    };

    private static bool Equal(object left, object right)
    {
        if (right is decimal && left is float or double or long or ulong)
        {
            try
            {
                return Convert.ToDecimal(left, CultureInfo.InvariantCulture) == (decimal)right;
            }
            catch (Exception error) when (error is OverflowException or InvalidCastException)
            {
                return false;
            }
        }

        return Equals(left, right);
    }
}
