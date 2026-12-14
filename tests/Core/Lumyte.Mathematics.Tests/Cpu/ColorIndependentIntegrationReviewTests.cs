using System.Numerics;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Independent baseline formulas and strict color-operation regression probes.</summary>
public sealed partial class ColorIndependentIntegrationReviewTests
{
    /// <summary>Paint and both clear adapters preserve the baseline operation sequence bit for bit.</summary>
    [Fact]
    public void ProductionPaintAndClearAdapterExpressionsMatchBaselineBits()
    {
        var random = new Random(61258);
        for (int i = 0; i < 4096; i++)
        {
            float channel = random.NextSingle();
            float alpha = random.NextSingle();
            var input = new SRgba<float>(channel, channel, channel, alpha);
            float paint = BaselinePaint(channel) * alpha;
            double clear = BaselineDecode(channel) * alpha;
            Assert.Equal(BitConverter.SingleToInt32Bits(paint), BitConverter.SingleToInt32Bits(input.ToLinear<float>().PremultiplyLinear<float>().R));
            Assert.Equal(BitConverter.DoubleToInt64Bits(clear), BitConverter.DoubleToInt64Bits(input.ToLinear<double>().PremultiplyLinear<double>().R));
        }
    }

    /// <summary>The UI raw adapter preserves mixed-precision arithmetic.</summary>
    [Fact]
    public void UiRawMatchesIndependentBaseline()
    {
        var random = new Random(61258);
        for (int i = 0; i < 1024; i++)
        {
            Vector4 from = new(random.NextSingle(), random.NextSingle(), random.NextSingle(), random.NextSingle());
            Vector4 to = new(random.NextSingle(), random.NextSingle(), random.NextSingle(), random.NextSingle());
            float amount = (random.NextSingle() * 3) - 1;
            Assert.Equal(BaselineUi(from, to, amount), Color.InterpolateSrgbLinearPremultipliedRaw(from, to, amount));
        }
    }

    /// <summary>Equal nonzero subnormal RGB must not disappear when only endpoint alpha differs.</summary>
    [Fact]
    public void StrictInterpolationRetainsSubnormalConstantRgbAcrossDifferentAlphas()
    {
        var first = new SRgba<double>(double.Epsilon, double.Epsilon, double.Epsilon, 0.25);
        SRgba<double> last = first.WithAlpha(0.75);
        Assert.Equal(new SRgba<double>(double.Epsilon, double.Epsilon, double.Epsilon, 0.5), first.InterpolateSrgbLinearPremultiplied(last, 0.5));
    }

    /// <summary>Different subnormal channels retain their exact low-segment interpolation before final rounding.</summary>
    [Fact]
    public void StrictInterpolationRetainsDifferentSubnormalRgb()
    {
        var first = new SRgba<double>(double.Epsilon, 0, 0, 1);
        var last = new SRgba<double>(2 * double.Epsilon, 0, 0, 1);
        Assert.Equal(2 * double.Epsilon, first.InterpolateSrgbLinearPremultiplied(last, 0.5).R);
    }

    /// <summary>Strict interpolation rejects mathematically negative alpha before rounding to signed zero.</summary>
    [Fact]
    public void StrictInterpolationRejectsNegativeAlphaThatRoundsToZero()
    {
        var first = new SRgba<double>(0, 0, 0, 0);
        var last = new SRgba<double>(0, 0, 0, double.Epsilon);
        Assert.Throws<ArgumentOutOfRangeException>(() => first.InterpolateSrgbLinearPremultiplied(last, -0.25));
    }

    /// <summary>Native double decode preserves the native threshold boundary.</summary>
    [Fact]
    public void DoubleDecodeAtNativeThresholdMatchesStatedPiecewiseFormula()
    {
        const double Channel = 0.04045;
        double expected = Channel / 12.92;
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(new SRgba<double>(Channel, Channel, Channel, 1).ToLinear<double>().R));
    }

    /// <summary>Toe cancellation is not valid when extrapolation leaves the linear transfer segment.</summary>
    [Fact]
    public void ToeExtrapolationUsesNonlinearEncodeOutsideToe()
    {
        var first = new SRgba<double>(0.01, 0, 0, 1);
        var last = new SRgba<double>(0.02, 0, 0, 1);
        double linear = (0.01 / 12.92) + (((0.02 / 12.92) - (0.01 / 12.92)) * 10);
        double expected = (1.055 * Math.Pow(linear, 1 / 2.4)) - 0.055;
        Assert.Equal(expected, first.InterpolateSrgbLinearPremultiplied(last, 10d).R, 14);
    }

    /// <summary>Eligible exact toe cancellation precedes rounded decoded unit validation.</summary>
    [Fact]
    public void SubnormalToeExtrapolationDoesNotValidateRoundedPipelineFirst()
    {
        var first = new SRgba<double>(6 * double.Epsilon, 0, 0, 1);
        var last = new SRgba<double>(7 * double.Epsilon, 0, 0, 1);
        Assert.Equal(5 * double.Epsilon, first.InterpolateSrgbLinearPremultiplied(last, -1d).R);
    }
}
