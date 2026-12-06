namespace Lumyte.Maps;

/// <summary>Immutable short-unit locale profiles without runtime CLDR lookup.</summary>
public sealed partial class MapStyleExpression
{
    private static string UnitSuffix(string locale, string unit, string formatted, char point)
    {
        string canonical = locale switch
        {
            "en" => "en-us",
            "de" => "de-de",
            "fr" => "fr-fr",
            "ja" => "ja-jp",
            "es" => "es-es",
            "it" => "it-it",
            "pt" => "pt-br",
            "hi" => "hi-in",
            _ => locale,
        };
        if (unit is "day" or "hour" or "minute" or "second")
        {
            string absolute = formatted.TrimStart('-');
            int decimalAt = absolute.IndexOf(point);
            string whole = decimalAt < 0 ? absolute : absolute[..decimalAt];
            bool singular = canonical == "pt-br" ? whole is "0" or "1" : whole == "1" && decimalAt < 0;
            return DurationSuffix(canonical, unit, singular);
        }

        return (canonical, unit) switch
        {
            ("en-us", "meter") => " m",
            ("en-us", "kilometer") => " km",
            ("en-us", "meter-per-second") => " m/s",
            ("en-us", "kilometer-per-hour") => " km/h",
            ("en-us", "celsius") => "°C",
            ("en-us", "percent") => "%",
            ("de-de", "meter") => " m",
            ("de-de", "kilometer") => " km",
            ("de-de", "meter-per-second") => " m/s",
            ("de-de", "kilometer-per-hour") => " km/h",
            ("de-de", "celsius") => " °C",
            ("de-de", "percent") => " %",
            ("fr-fr", "meter") => " m",
            ("fr-fr", "kilometer") => " km",
            ("fr-fr", "meter-per-second") => " m/s",
            ("fr-fr", "kilometer-per-hour") => " km/h",
            ("fr-fr", "celsius") => " °C",
            ("fr-fr", "percent") => " %",
            ("ja-jp", "meter") => " m",
            ("ja-jp", "kilometer") => " km",
            ("ja-jp", "meter-per-second") => " m/s",
            ("ja-jp", "kilometer-per-hour") => " km/h",
            ("ja-jp", "celsius") => "°C",
            ("ja-jp", "percent") => "%",
            ("es-es", "meter") => " m",
            ("es-es", "kilometer") => " km",
            ("es-es", "meter-per-second") => " m/s",
            ("es-es", "kilometer-per-hour") => " km/h",
            ("es-es", "celsius") => " °C",
            ("es-es", "percent") => " %",
            ("it-it", "meter") => " m",
            ("it-it", "kilometer") => " km",
            ("it-it", "meter-per-second") => " m/s",
            ("it-it", "kilometer-per-hour") => " km/h",
            ("it-it", "celsius") => " °C",
            ("it-it", "percent") => "%",
            ("pt-br", "meter") => " m",
            ("pt-br", "kilometer") => " km",
            ("pt-br", "meter-per-second") => " m/s",
            ("pt-br", "kilometer-per-hour") => " km/h",
            ("pt-br", "celsius") => " °C",
            ("pt-br", "percent") => "%",
            ("hi-in", "meter") => " मी",
            ("hi-in", "kilometer") => " कि॰मी॰",
            ("hi-in", "meter-per-second") => " मी॰/से॰",
            ("hi-in", "kilometer-per-hour") => " कि॰मी॰/घं॰",
            ("hi-in", "celsius") => "°से॰",
            ("hi-in", "percent") => "%",
            ("en-in", "meter") => " m",
            ("en-in", "kilometer") => " km",
            ("en-in", "meter-per-second") => " m/s",
            ("en-in", "kilometer-per-hour") => " kph",
            ("en-in", "celsius") => "°C",
            ("en-in", "percent") => "%",
            _ => throw new InvalidOperationException("Unit is outside the prepared short-unit profile."),
        };
    }
}
