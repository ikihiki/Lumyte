using System.Numerics;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Checks logical component layouts independently of binary encoding and color space.</summary>
public sealed partial class TypedColorLayoutTests
{
    private static void Check<T>()
        where T : INumber<T>
    {
        T one = T.One;
        T two = T.CreateChecked(2);
        T three = T.CreateChecked(3);
        T four = T.CreateChecked(4);
        var expected = new SRgba<T>(one, two, three, four);
        Assert.Equal(expected, new SRgb<T>(one, two, three).ToRgba(four));
        Assert.Equal(expected, new SBgr<T>(three, two, one).ToRgba(four));
        Assert.Equal(expected, new SBgra<T>(three, two, one, four).ToRgba());
        Assert.Equal(expected, new SArgb<T>(four, one, two, three).ToRgba());
        Assert.Equal(expected, new SAbgr<T>(four, three, two, one).ToRgba());
        Assert.Equal(new SRgba<T>(two, two, two, four), new SGrayAlpha<T>(two, four).ToRgba());
        Assert.Equal(new SRgba<T>(two, two, two, four), new SGray<T>(two).ToRgba(four));
        Assert.Equal(new SRgba<double>(0.25, 0.5, 0.75, 1), new SBgra<T>(three, two, one, four).NormalizeUnorm<double>(four));
        Assert.Equal(new SRgba<double>(0.25, 0.5, 0.75, 1), new SRgb<T>(one, two, three).NormalizeUnorm<double>(four));
        Assert.Equal(new SRgba<double>(0.5, 0.5, 0.5, 1), new SGray<T>(two).NormalizeUnorm<double>(four));
    }
}
