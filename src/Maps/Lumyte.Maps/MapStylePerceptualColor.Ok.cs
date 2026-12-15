using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

// Adapted from style-spec27.1.0 color_spaces.ts/Color.interpolate.
// The exact matrices and premultiplied OKLab/OKLCH conventions follow that reference.
// See MapLibre-LICENSE.txt for retained upstream copyright and redistribution terms.
internal static partial class MapStylePerceptualColor
{
    private static ReadOnlySpan<double> LinearSrgbToXyz =>
    [
        506752d / 1228815, 87881d / 245763, 12673d / 70218,
        87098d / 409605, 175762d / 245763, 12673d / 175545,
        7918d / 409605, 87881d / 737289, 1001167d / 1053270,
    ];

    private static ReadOnlySpan<double> XyzToLinearSrgb =>
    [
        12831d / 3959, -329d / 214, -1974d / 3959,
        -851781d / 878810, 1648619d / 878810, 36519d / 878810,
        705d / 12673, -2585d / 12673, 705d / 667,
    ];

    private static ReadOnlySpan<double> XyzToLms =>
    [
        0.819022437996703, 0.3619062600528904, -0.1288737815209879,
        0.0329836539323885, 0.9292868615863434, 0.0361446663506424,
        0.0481771893596242, 0.2642395317527308, 0.6335478284694309,
    ];

    private static ReadOnlySpan<double> LmsToOklab =>
    [
        0.210454268309314, 0.7936177747023054, -0.0040720430116193,
        1.9779985324311684, -2.4285922420485799, 0.450593709617411,
        0.0259040424655478, 0.7827717124575296, -0.8086757549230774,
    ];

    private static ReadOnlySpan<double> OklabToLms =>
    [
        1, 0.3963377773761749, 0.2158037573099136,
        1, -0.1055613458156586, -0.0638541728258133,
        1, -0.0894841775298119, -1.2914855480194092,
    ];

    private static ReadOnlySpan<double> LmsToXyz =>
    [
        1.2268798758459243, -0.5578149944602171, 0.2813910456659647,
        -0.0405757452148008, 1.112286803280317, -0.0717110580655164,
        -0.0763729366746601, -0.4214933324022432, 1.5869240198367816,
    ];

    private static SRgba<float> InterpolateOk(SRgba<float> from, SRgba<float> to, double amount, bool cylindrical)
    {
        (double l0, double a0, double b0) = ToOklab(from);
        (double l1, double a1, double b1) = ToOklab(to);
        double alpha = Mix(from.A, to.A, amount);
        double divisor = alpha == 0 ? 1 : alpha;
        double light = Mix(l0 * from.A, l1 * to.A, amount) / divisor;
        double a;
        double b;
        if (cylindrical)
        {
            double c0 = Math.Sqrt((a0 * a0) + (b0 * b0));
            double c1 = Math.Sqrt((a1 * a1) + (b1 * b1));
            double h0 = c0 <= 0.000004 ? double.NaN : ((Math.Atan2(b0, a0) * 180 / Math.PI) + 360) % 360;
            double h1 = c1 <= 0.000004 ? double.NaN : ((Math.Atan2(b1, a1) * 180 / Math.PI) + 360) % 360;
            c0 = double.IsNaN(h0) ? 0 : c0;
            c1 = double.IsNaN(h1) ? 0 : c1;
            if (double.IsNaN(h0) && double.IsNaN(h1))
            {
                h0 = h1 = 0;
            }
            else
            {
                h0 = double.IsNaN(h0) ? h1 : h0;
                h1 = double.IsNaN(h1) ? h0 : h1;
            }

            if (h1 - h0 > 180)
            {
                h0 += 360;
            }
            else if (h1 - h0 < -180)
            {
                h1 += 360;
            }

            double hue = Mix(h0, h1, amount) * Math.PI / 180;
            double chroma = Math.Min(Mix(c0 * from.A, c1 * to.A, amount) / divisor, 1e6);
            a = chroma * Math.Cos(hue);
            b = chroma * Math.Sin(hue);
        }
        else
        {
            a = Mix(a0 * from.A, a1 * to.A, amount) / divisor;
            b = Mix(b0 * from.A, b1 * to.A, amount) / divisor;
        }

        return FromOklab(light, a, b, alpha);
    }

    private static (double L, double A, double B) ToOklab(SRgba<float> color)
    {
        (double l, double m, double s) = Multiply(XyzToLms, Multiply(LinearSrgbToXyz, (Linear(color.R), Linear(color.G), Linear(color.B))));
        return Multiply(LmsToOklab, (Math.Cbrt(l), Math.Cbrt(m), Math.Cbrt(s)));
    }

    private static SRgba<float> FromOklab(double light, double a, double b, double alpha)
    {
        (double l, double m, double s) = Multiply(OklabToLms, (light, a, b));
        (double r, double g, double blue) = Multiply(XyzToLinearSrgb, Multiply(LmsToXyz, (l * l * l, m * m * m, s * s * s)));
        r = EncodedOk(r);
        g = EncodedOk(g);
        blue = EncodedOk(blue);
        if (!double.IsFinite(r) || !double.IsFinite(g) || !double.IsFinite(blue) || !double.IsFinite(alpha))
        {
            throw new InvalidOperationException("Non-finite OKLab color output.");
        }

        return new((float)Math.Clamp(r, 0, 1), (float)Math.Clamp(g, 0, 1), (float)Math.Clamp(blue, 0, 1), (float)Math.Clamp(alpha, 0, 1));
    }

    private static (double X, double Y, double Z) Multiply(ReadOnlySpan<double> matrix, (double X, double Y, double Z) value)
        => ((matrix[0] * value.X) + (matrix[1] * value.Y) + (matrix[2] * value.Z),
            (matrix[3] * value.X) + (matrix[4] * value.Y) + (matrix[5] * value.Z),
            (matrix[6] * value.X) + (matrix[7] * value.Y) + (matrix[8] * value.Z));

    private static double EncodedOk(double value)
        => Math.Abs(value) > 0.0031308 ? Math.Sign(value) * ((1.055 * Math.Pow(Math.Abs(value), 1 / 2.4)) - 0.055) : 12.92 * value;
}
