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
        if (key.StartsWith('$') && key is not ("$type" or "$id"))
        {
            throw new NotSupportedException("Only $type and $id are supported among special filter keys.");
        }

        object[] values = args.Skip(1).Select(Scalar).ToArray();
        if ((op is "has" or "!has" && values.Length != 0)
            || (op is "==" or "!=" or ">" or ">=" or "<" or "<=" && values.Length != 1)
            || op is not ("has" or "!has" or "==" or "!=" or "in" or "!in" or ">" or ">=" or "<" or "<="))
        {
            throw new NotSupportedException($"Unsupported filter operator or arity: {op}.");
        }

        return feature =>
        {
            object? actual = key == "$id" ? feature.Id : key == "$type" ? feature.GeometryType switch
            {
                MapGeometryType.Point => "Point",
                MapGeometryType.LineString => "LineString",
                _ => "Polygon",
            } : null;
            foreach (MapTileAttribute attribute in feature.Attributes)
            {
                if (!key.StartsWith('$') && key == attribute.Name)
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
                ">" => Compare(actual, values[0]) is > 0,
                ">=" => Compare(actual, values[0]) is >= 0,
                "<" => Compare(actual, values[0]) is < 0,
                "<=" => Compare(actual, values[0]) is <= 0,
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

    private static int? Compare(object? left, object right)
    {
        if (left is string a && right is string b)
        {
            return string.CompareOrdinal(a, b);
        }

        if (right is decimal literal && MapStyleNumber.IsNumber(left))
        {
            if (left is double or float)
            {
                if (!MapStyleNumber.TryGet(left, out double number))
                {
                    return null;
                }

                // Keep integral MVT values exact even when the literal exceeds double precision.
                if (double.IsInteger(number) && number >= long.MinValue && number < 18446744073709551616d)
                {
                    return ((decimal)(Int128)number).CompareTo(literal);
                }

                return number.CompareTo((double)literal);
            }

            return Convert.ToDecimal(left, CultureInfo.InvariantCulture).CompareTo(literal);
        }

        return null;
    }

    private static bool Equal(object left, object right)
    {
        if (right is decimal)
        {
            return Compare(left, right) == 0;
        }

        return Equals(left, right);
    }
}
