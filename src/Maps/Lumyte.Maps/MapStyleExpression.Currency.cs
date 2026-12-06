namespace Lumyte.Maps;

/// <summary>Explicit immutable currency display profiles; no runtime CLDR/resource discovery.</summary>
public sealed partial class MapStyleExpression
{
    private static (string Prefix, string Suffix, int Digits) CurrencyPattern(string locale, string code)
    {
        if (code is "CAD" or "AUD" or "CNY" or "CHF" or "INR" or "KRW" or "KWD" or "BHD")
        {
            return ExtendedCurrencyPattern(locale, code);
        }

        string symbol = code switch
        {
            "USD" => "$",
            "EUR" => "€",
            "GBP" => "£",
            "JPY" => "¥",
            _ => throw new InvalidOperationException("Currency is outside the prepared USD/EUR/GBP/JPY profile."),
        };
        int digits = code == "JPY" ? 0 : 2;
        if (locale is "fr" or "fr-fr")
        {
            symbol = code switch { "USD" => "$US", "GBP" => "£GB", "JPY" => "JPY", _ => symbol };
        }
        else if (locale is "es" or "es-es")
        {
            symbol = code switch { "USD" => "US$", "GBP" => "GBP", "JPY" => "JPY", _ => symbol };
        }
        else if (locale is "it" or "it-it")
        {
            symbol = code switch { "USD" => "USD", "JPY" => "JPY", _ => symbol };
        }

        if (locale is "de" or "de-de" or "fr" or "fr-fr" or "es" or "es-es" or "it" or "it-it")
        {
            return (string.Empty, "\u00a0" + symbol, digits);
        }

        if (code == "JPY")
        {
            symbol = locale is "ja" or "ja-jp" ? "￥" : locale is "hi" or "hi-in" or "en-in" or "pt" or "pt-br" ? "JP¥" : symbol;
        }

        if (locale is "pt" or "pt-br")
        {
            return ((code == "USD" ? "US$" : symbol) + "\u00a0", string.Empty, digits);
        }

        return (symbol, string.Empty, digits);
    }
}
