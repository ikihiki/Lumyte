using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Checks raw edge arithmetic independently of domain empty policies.</summary>
public sealed partial class CoordinateGeometryTests
{
    private static void AssertBits((double Left, double Top, double Right, double Bottom) expected, (double Left, double Top, double Right, double Bottom) actual)
    {
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Left), BitConverter.DoubleToInt64Bits(actual.Left));
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Top), BitConverter.DoubleToInt64Bits(actual.Top));
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Right), BitConverter.DoubleToInt64Bits(actual.Right));
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Bottom), BitConverter.DoubleToInt64Bits(actual.Bottom));
    }
}
