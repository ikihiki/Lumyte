using System.Numerics;

namespace Lumyte.Mathematics.Tests;

/// <summary>Independent baseline formulas and strict color-operation regression probes.</summary>
public sealed partial class ColorIndependentIntegrationReviewTests
{
    private static float BaselinePaint(float value) => value <= 0.04045f ? value / 12.92f : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);

    private static double BaselineDecode(float value) => value <= 0.04045f ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    private static float BaselineEncode(double value) => (float)(value <= 0.0031308 ? value * 12.92 : (1.055 * Math.Pow(value, 1 / 2.4)) - 0.055);

    private static Vector4 BaselineUi(Vector4 from, Vector4 to, float amount)
    {
        if (amount == 0)
        {
            return from;
        }

        if (amount == 1)
        {
            return to;
        }

        double alpha = from.W + ((to.W - from.W) * (double)amount);
        if (alpha == 0)
        {
            return default;
        }

        float Channel(float first, float last) => BaselineEncode(((BaselineDecode(first) * from.W) + (((BaselineDecode(last) * to.W) - (BaselineDecode(first) * from.W)) * amount)) / alpha);
        return new(Channel(from.X, to.X), Channel(from.Y, to.Y), Channel(from.Z, to.Z), (float)alpha);
    }
}
