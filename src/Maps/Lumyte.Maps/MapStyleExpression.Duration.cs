namespace Lumyte.Maps;

/// <summary>Short duration units select grammatical forms from rounded visible numeric operands.</summary>
public sealed partial class MapStyleExpression
{
    private static string DurationSuffix(string locale, string unit, bool singular)
        => (locale, unit) switch
        {
            ("en-us", "day") => singular ? " day" : " days",
            ("en-us", "hour") => " hr",
            ("en-us", "minute") => " min",
            ("en-us", "second") => " sec",
            ("de-de", "day") => " Tg.",
            ("de-de", "hour") => " Std.",
            ("de-de", "minute") => " Min.",
            ("de-de", "second") => " Sek.",
            ("fr-fr", "day") => " j",
            ("fr-fr", "hour") => " h",
            ("fr-fr", "minute") => " min",
            ("fr-fr", "second") => " s",
            ("ja-jp", "day") => " 日",
            ("ja-jp", "hour") => " 時間",
            ("ja-jp", "minute") => " 分",
            ("ja-jp", "second") => " 秒",
            ("es-es", "day") => " d",
            ("es-es", "hour") => " h",
            ("es-es", "minute") => " min",
            ("es-es", "second") => " s",
            ("it-it", "day") => singular ? " giorno" : " giorni",
            ("it-it", "hour") => " h",
            ("it-it", "minute") => " min",
            ("it-it", "second") => " s",
            ("pt-br", "day") => singular ? " dia" : " dias",
            ("pt-br", "hour") => " h",
            ("pt-br", "minute") => " min",
            ("pt-br", "second") => " s",
            ("hi-in", "day") => " दिन",
            ("hi-in", "hour") => " घं॰",
            ("hi-in", "minute") => " मि॰",
            ("hi-in", "second") => " से॰",
            ("en-in", "day") => singular ? " day" : " days",
            ("en-in", "hour") => singular ? " hr" : " hrs",
            ("en-in", "minute") => singular ? " min" : " mins",
            ("en-in", "second") => singular ? " sec" : " secs",
            _ => throw new InvalidOperationException("Duration locale is outside the prepared profile."),
        };
}
