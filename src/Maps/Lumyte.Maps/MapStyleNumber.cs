using System.Globalization;

namespace Lumyte.Maps;

/// <summary>Strict CLR numeric representations for JSON/MVT style values, without scalar coercion.</summary>
internal static class MapStyleNumber
{
    internal static bool IsNumber(object? value)
        => value is double or float or long or ulong or int or uint or short or ushort or byte or sbyte or decimal;

    internal static bool TryGet(object? value, out double number)
    {
        if (!IsNumber(value))
        {
            number = 0;
            return false;
        }

        number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        return double.IsFinite(number);
    }

    internal static double Require(object? value)
        => TryGet(value, out double number) ? number : throw new InvalidOperationException("Expected a finite numeric style value.");
}
