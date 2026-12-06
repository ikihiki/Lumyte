using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace Lumyte.Maps;

/// <summary>Deterministic bounded decimal number formatting, without ambient locale or runtime resource lookup.</summary>
public sealed partial class MapStyleExpression
{
    private static Func<Evaluation, object?> CompileNumberFormat(JsonElement value, ref int nodes, Dictionary<string, Func<Evaluation, object?>>? variables)
    {
        Require(value.GetArrayLength() == 3 && value[2].ValueKind == JsonValueKind.Object, "number-format options");
        Func<Evaluation, object?> number = Compile(value[1], ref nodes, variables);
        Func<Evaluation, object?>? locale = null, minimum = null, maximum = null, currency = null, unit = null;
        int count = 0;
        foreach (JsonProperty option in value[2].EnumerateObject())
        {
            Require(++count <= 5 && option.Name is "unit" or "currency" or "locale" or "min-fraction-digits" or "max-fraction-digits", "number-format decimal options");

            // Preserve the pinned parser's falsy literal option omission, including max-fraction-digits:0.
            if (option.Value.ValueKind is JsonValueKind.Null or JsonValueKind.False ||
                (option.Value.ValueKind == JsonValueKind.Number && option.Value.GetDouble() == 0) ||
                (option.Value.ValueKind == JsonValueKind.String && option.Value.GetString() == string.Empty))
            {
                continue;
            }

            Func<Evaluation, object?> expression = Compile(option.Value, ref nodes, variables);
            switch (option.Name)
            {
                case "locale": locale = expression; break;
                case "currency": currency = expression; break;
                case "unit": unit = expression; break;
                case "min-fraction-digits": minimum = expression; break;
                case "max-fraction-digits": maximum = expression; break;
            }
        }

        Require(currency is null || unit is null, "number-format currency and unit are mutually exclusive");
        return context =>
        {
            if (--context.RemainingNumberFormats < 0 || (context.RemainingCollectionBytes -= 4096) < 0)
            {
                throw new InvalidOperationException("number-format exceeds operation or collection scratch capacity.");
            }

            string language = locale is null ? "en-US" : locale(context) as string ?? throw new InvalidOperationException("number-format locale must be a string.");
            if (language.Length > 64)
            {
                throw new InvalidOperationException("number-format locale exceeds64 characters.");
            }

            (string group, char point, int secondary, int groupingMinimum) = language.ToLowerInvariant() switch
            {
                "en" or "en-us" or "ja" or "ja-jp" => (",", '.', 3, 4),
                "de" or "de-de" or "pt" or "pt-br" => (".", ',', 3, 4),
                "es" or "es-es" or "it" or "it-it" => (".", ',', 3, 5),
                "hi" or "hi-in" or "en-in" => (",", '.', 2, 4),
                "fr" or "fr-fr" => ("\u202f", ',', 3, 4),
                _ => throw new InvalidOperationException("number-format decimal locale is outside the prepared locale profile."),
            };
            string? unitName = unit is null ? null : unit(context) as string ?? throw new InvalidOperationException("Unit must be a string.");
            if (unitName is { Length: > 32 })
            {
                throw new InvalidOperationException("Unit name exceeds32 characters.");
            }

            string? code = currency is null ? null : currency(context) as string ?? throw new InvalidOperationException("Currency must be a string.");
            if (code is not null && (code.Length != 3 || code.Any(character => !((character >= 'A' && character <= 'Z') || (character >= 'a' && character <= 'z')))))
            {
                throw new InvalidOperationException("Currency requires a three-letter prepared code.");
            }

            code = code?.ToUpperInvariant();
            (string prefix, string suffix, int digits) = code is null ? (string.Empty, string.Empty, 0) : CurrencyPattern(language.ToLowerInvariant(), code);
            int? suppliedMax = maximum is null ? null : FractionDigits(maximum(context));
            int min = minimum is null ? code is null ? 0 : Math.Min(digits, suppliedMax ?? digits) : FractionDigits(minimum(context));
            int max = suppliedMax ?? Math.Max(code is null ? 3 : digits, min);
            if (min > max)
            {
                throw new InvalidOperationException("number-format minimum fraction exceeds maximum.");
            }

            string formatted = DecimalNumber(Numeric(number(context)), min, max, group, point, secondary, groupingMinimum);
            string unitSuffix = unitName is null ? string.Empty : UnitSuffix(language.ToLowerInvariant(), unitName, formatted, point);
            return code is null ? formatted + unitSuffix : formatted.StartsWith('-') ? "-" + prefix + formatted[1..] + suffix : prefix + formatted + suffix;
        };
    }

    private static int FractionDigits(object? value)
    {
        double digits = Numeric(value);
        if (digits < 0 || digits > 100)
        {
            throw new InvalidOperationException("number-format fraction digits must be in[0,100].");
        }

        return (int)Math.Floor(digits);
    }

    private static string DecimalNumber(double value, int minimum, int maximum, string separator, char point, int secondary, int groupingMinimum)
    {
        bool negative = BitConverter.DoubleToInt64Bits(value) < 0;
        string representation = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
        int exponentAt = representation.IndexOf('E');
        int exponent = exponentAt < 0 ? 0 : int.Parse(representation.AsSpan(exponentAt + 1), CultureInfo.InvariantCulture);
        string mantissa = exponentAt < 0 ? representation : representation[..exponentAt];
        int decimalAt = mantissa.IndexOf('.');
        int scale = (decimalAt < 0 ? 0 : mantissa.Length - decimalAt - 1) - exponent;
        var integer = BigInteger.Parse(mantissa.Replace(".", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture);
        int shift = maximum - scale;
        var power = BigInteger.Pow(10, Math.Abs(shift));
        if (shift >= 0)
        {
            integer *= power;
        }
        else
        {
            integer = BigInteger.DivRem(integer, power, out BigInteger remainder);
            if (remainder * 2 >= power)
            {
                integer++;
            }
        }

        string digits = integer.ToString(CultureInfo.InvariantCulture).PadLeft(maximum + 1, '0');
        int whole = digits.Length - maximum;
        int end = digits.Length;
        while (end > whole + minimum && digits[end - 1] == '0')
        {
            end--;
        }

        var output = new StringBuilder(512);
        if (negative)
        {
            output.Append('-');
        }

        for (int index = 0; index < whole; index++)
        {
            if (index > 0 && whole >= groupingMinimum && (whole - index >= 3) && (whole - index - 3) % secondary == 0)
            {
                output.Append(separator);
            }

            output.Append(digits[index]);
        }

        if (end > whole)
        {
            output.Append(point);
            output.Append(digits.AsSpan(whole, end - whole));
        }

        return output.ToString();
    }
}
