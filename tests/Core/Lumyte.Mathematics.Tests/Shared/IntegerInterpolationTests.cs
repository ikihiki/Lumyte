using System.Numerics;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Verifies exact integer rounding independently of animation and floating-point decimal conversion.</summary>
public sealed partial class IntegerInterpolationTests
{
    private static void AssertMatchesOracle(long from, long to, float amount)
    {
        BigInteger divisor = BigInteger.One << 149;
        var weight = new BigInteger(Math.ScaleB(amount, 149));
        BigInteger numerator = (from * divisor) + (((BigInteger)to - from) * weight);
        var rounded = BigInteger.DivRem(numerator, divisor, out BigInteger remainder);
        BigInteger twiceRemainder = BigInteger.Abs(remainder) * 2;
        if (twiceRemainder > divisor || (twiceRemainder == divisor && !rounded.IsEven))
        {
            rounded += numerator.Sign;
        }

        if (rounded < long.MinValue || rounded > long.MaxValue)
        {
            Assert.Throws<OverflowException>(() => IntegerInterpolation.Linear(from, to, amount));
        }
        else
        {
            Assert.Equal((long)rounded, IntegerInterpolation.Linear(from, to, amount));
        }
    }
}
