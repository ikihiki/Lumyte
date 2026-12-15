using System.Numerics;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Checks logical component layouts independently of binary encoding and color space.</summary>
public sealed partial class LinearTypedColorLayoutTests
{
    private static void Check<T>()
        where T : INumber<T>
    {
        T one = T.One;
        T two = T.CreateChecked(2);
        T three = T.CreateChecked(3);
        T four = T.CreateChecked(4);
        var expected = new LRgba<T>(one, two, three, four);
        Assert.Equal(expected, new LRgb<T>(one, two, three).ToRgba(four));
        Assert.Equal(expected, new LBgr<T>(three, two, one).ToRgba(four));
        Assert.Equal(expected, new LBgra<T>(three, two, one, four).ToRgba());
        Assert.Equal(expected, new LArgb<T>(four, one, two, three).ToRgba());
        Assert.Equal(expected, new LAbgr<T>(four, three, two, one).ToRgba());
        Assert.Equal(new LRgba<T>(two, two, two, four), new LGrayAlpha<T>(two, four).ToRgba());
        Assert.Equal(new LRgba<T>(two, two, two, four), new LGray<T>(two).ToRgba(four));
        Assert.Equal(new LRgba<double>(0.25, 0.5, 0.75, 1), new LBgra<T>(three, two, one, four).NormalizeUnorm<double>(four));
        Assert.Equal(new LRgba<double>(0.25, 0.5, 0.75, 1), new LRgb<T>(one, two, three).NormalizeUnorm<double>(four));
        Assert.Equal(new LRgba<double>(0.5, 0.5, 0.5, 1), new LGray<T>(two).NormalizeUnorm<double>(four));
    }
}
