using System.Globalization;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

internal static class MapStyleColor
{
    internal static SRgba<float> Rgba(double r, double g, double b, double a)
    {
        if (!double.IsFinite(r) || !double.IsFinite(g) || !double.IsFinite(b) || !double.IsFinite(a) || r < 0 || r > 255 || g < 0 || g > 255 || b < 0 || b > 255 || a < 0 || a > 1)
        {
            throw new InvalidOperationException("Color components are outside the supported range.");
        }

        return new((float)(r / 255), (float)(g / 255), (float)(b / 255), (float)a);
    }

    internal static bool TryParse(string text, out SRgba<float> result)
    {
        result = default;
        text = text.Trim().ToLowerInvariant();
        if (text == "transparent")
        {
            return true;
        }

        if (CssColors.All.TryGetValue(text, out SRgba8 named))
        {
            result = Rgba(named.R, named.G, named.B, named.A / 255d);
            return true;
        }

        if (text.StartsWith('#') && text.Length is 4 or 5 or 7 or 9)
        {
            string hex = text[1..];
            if (hex.Length <= 4)
            {
                hex = string.Concat(hex.Select(c => new string(c, 2)));
            }

            if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgba))
            {
                return false;
            }

            if (hex.Length == 6)
            {
                rgba = (rgba << 8) | 255;
            }

            result = Rgba(rgba >> 24, (rgba >> 16) & 255, (rgba >> 8) & 255, (rgba & 255) / 255d);
            return true;
        }

        int open = text.IndexOf('(');
        if (open < 0 || !text.EndsWith(')'))
        {
            return false;
        }

        string function = text[..open];
        string[] parts = text[(open + 1)..^1].Split(',', StringSplitOptions.TrimEntries);
        bool hsl = function is "hsl" or "hsla";
        if (function is not ("rgb" or "rgba" or "hsl" or "hsla") || parts.Length != (function is "rgba" or "hsla" ? 4 : 3))
        {
            return false;
        }

        double[] values = new double[4];
        values[3] = 1;
        for (int i = 0; i < parts.Length; i++)
        {
            bool percent = parts[i].EndsWith('%');
            string value = percent ? parts[i][..^1] : parts[i];
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
            {
                return false;
            }

            if (hsl && i is 1 or 2 && !percent)
            {
                return false;
            }

            values[i] = percent ? number * (i == 3 || hsl ? 0.01 : 2.55) : number;
        }

        if (hsl)
        {
            double hue = (((values[0] % 360) + 360) % 360) / 60;
            double saturation = Math.Clamp(values[1], 0, 1);
            double lightness = Math.Clamp(values[2], 0, 1);
            double chroma = (1 - Math.Abs((2 * lightness) - 1)) * saturation;
            double x = chroma * (1 - Math.Abs((hue % 2) - 1));
            double m = lightness - (chroma / 2);
            (double r, double g, double b) = hue switch
            {
                < 1 => (chroma, x, 0d),
                < 2 => (x, chroma, 0d),
                < 3 => (0d, chroma, x),
                < 4 => (0d, x, chroma),
                < 5 => (x, 0d, chroma),
                _ => (chroma, 0d, x),
            };
            values[0] = (r + m) * 255;
            values[1] = (g + m) * 255;
            values[2] = (b + m) * 255;
        }

        result = Rgba(Math.Clamp(values[0], 0, 255), Math.Clamp(values[1], 0, 255), Math.Clamp(values[2], 0, 255), Math.Clamp(values[3], 0, 1));
        return true;
    }
}
