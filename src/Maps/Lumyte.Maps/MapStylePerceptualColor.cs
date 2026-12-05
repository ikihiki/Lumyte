using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

// Adapted from MapLibre style-spec27.1.0 color_spaces.ts and Color.interpolate,
// including D50 adaptation, neutral-hue and shortest-arc behavior.
// Copyright (c) 2020 MapLibre contributors; portions Copyright2010-2016 Mike Bostock.
// See MapLibre-LICENSE.txt for retained BSD-3-Clause notices and distribution terms.
internal static partial class MapStylePerceptualColor
{
    internal static SRgba<float> Color(object? value) => value switch
    {
        SRgba<float> color => color,
        string text when MapStyleColor.TryParse(text, out SRgba<float> color) => color,
        _ => throw new InvalidOperationException("Perceptual interpolation requires color outputs."),
    };

    internal static SRgba<float> Interpolate(SRgba<float> from, SRgba<float> to, double amount, string op)
        => op is "interpolate-oklab" or "interpolate-oklch" ? InterpolateOk(from, to, amount, op == "interpolate-oklch")
            : InterpolateLab(from, to, amount, op == "interpolate-hcl");

    private static SRgba<float> InterpolateLab(SRgba<float> from, SRgba<float> to, double amount, bool cylindrical)
    {
        (double l0, double a0, double b0) = ToLab(from);
        (double l1, double a1, double b1) = ToLab(to);
        double light = Mix(l0, l1, amount);
        double a;
        double b;
        if (cylindrical)
        {
            double c0 = Math.Sqrt((a0 * a0) + (b0 * b0));
            double c1 = Math.Sqrt((a1 * a1) + (b1 * b1));
            double h0 = Hue(a0, b0, c0);
            double h1 = Hue(a1, b1, c1);
            double hue;
            double chroma = Mix(c0, c1, amount);
            if (!double.IsNaN(h0) && !double.IsNaN(h1))
            {
                double distance = h1 - h0;
                if (distance > 180)
                {
                    distance -= 360;
                }
                else if (distance < -180)
                {
                    distance += 360;
                }

                hue = h0 + (distance * amount);
            }
            else if (!double.IsNaN(h0))
            {
                hue = h0;
                if (l1 is 0 or 1)
                {
                    chroma = c0;
                }
            }
            else if (!double.IsNaN(h1))
            {
                hue = h1;
                if (l0 is 0 or 1)
                {
                    chroma = c1;
                }
            }
            else
            {
                hue = 0;
            }

            double radians = hue * Math.PI / 180;
            a = Math.Cos(radians) * chroma;
            b = Math.Sin(radians) * chroma;
        }
        else
        {
            a = Mix(a0, a1, amount);
            b = Mix(b0, b1, amount);
        }

        return FromLab(light, a, b, Mix(from.A, to.A, amount));
    }

    private static double Mix(double from, double to, double amount) => from + ((to - from) * amount);

    private static double Hue(double a, double b, double chroma)
        => Math.Floor((chroma * 10000) + 0.5) == 0 ? double.NaN : ((Math.Atan2(b, a) * 180 / Math.PI) + 360) % 360;

    private static (double L, double A, double B) ToLab(SRgba<float> color)
    {
        double r = Linear(color.R);
        double g = Linear(color.G);
        double b = Linear(color.B);
        double y = LabTransfer((0.2225045 * r) + (0.7168786 * g) + (0.0606169 * b));
        double x = r == g && g == b ? y : LabTransfer(((0.4360747 * r) + (0.3850649 * g) + (0.1430804 * b)) / 0.96422);
        double z = r == g && g == b ? y : LabTransfer(((0.0139322 * r) + (0.0971045 * g) + (0.7141733 * b)) / 0.82521);
        return ((116 * y) - 16, 500 * (x - y), 200 * (y - z));
    }

    private static SRgba<float> FromLab(double light, double a, double b, double alpha)
    {
        double y = (light + 16) / 116;
        double x = 0.96422 * XyzTransfer(y + (a / 500));
        double z = 0.82521 * XyzTransfer(y - (b / 200));
        y = XyzTransfer(y);
        double r = Encoded((3.1338561 * x) - (1.6168667 * y) - (0.4906146 * z));
        double g = Encoded((-0.9787684 * x) + (1.9161415 * y) + (0.033454 * z));
        double blue = Encoded((0.0719453 * x) - (0.2289914 * y) + (1.4052427 * z));
        if (!double.IsFinite(r) || !double.IsFinite(g) || !double.IsFinite(blue) || !double.IsFinite(alpha))
        {
            throw new InvalidOperationException("Non-finite perceptual color output.");
        }

        // Drawing2D consumes bounded sRGB. Unclipped intermediate gamut retention is not yet supported.
        return new((float)Math.Clamp(r, 0, 1), (float)Math.Clamp(g, 0, 1), (float)Math.Clamp(blue, 0, 1), (float)Math.Clamp(alpha, 0, 1));
    }

    private static double Linear(double value)
        => Math.Abs(value) <= 0.04045 ? value / 12.92 : Math.Sign(value) * Math.Pow((Math.Abs(value) + 0.055) / 1.055, 2.4);

    private static double Encoded(double value)
        => Math.Abs(value) <= 0.00304 ? 12.92 * value : Math.Sign(value) * ((1.055 * Math.Pow(Math.Abs(value), 1 / 2.4)) - 0.055);

    private static double LabTransfer(double value)
        => value > Math.Pow(6d / 29, 3) ? Math.Pow(value, 1d / 3) : (value / (3 * Math.Pow(6d / 29, 2))) + (4d / 29);

    private static double XyzTransfer(double value)
        => value > 6d / 29 ? value * value * value : 3 * Math.Pow(6d / 29, 2) * (value - (4d / 29));
}
