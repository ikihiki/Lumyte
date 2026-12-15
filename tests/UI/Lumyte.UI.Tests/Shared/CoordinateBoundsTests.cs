using Xunit;

namespace Lumyte.UI.Tests;

/// <summary>Checks canonical half-open bounds and retained UI adapters.</summary>
public sealed partial class CoordinateBoundsTests
{
    private static void AssertBits(UiInputBounds expected, UiInputBounds actual)
    {
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Left), BitConverter.DoubleToInt64Bits(actual.Left));
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Top), BitConverter.DoubleToInt64Bits(actual.Top));
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Right), BitConverter.DoubleToInt64Bits(actual.Right));
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected.Bottom), BitConverter.DoubleToInt64Bits(actual.Bottom));
    }
}
