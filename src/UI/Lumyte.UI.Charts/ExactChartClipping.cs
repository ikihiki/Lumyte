using System.Numerics;

namespace Lumyte.UI.Charts;

// Rare high-dynamic-range edges use exact dyadic coordinates to avoid cancelling boundary intersections.
internal static class ExactChartClipping
{
    internal static ChartSegment? Build(ChartPoint a, ChartPoint b, ChartViewport viewport)
    {
        BigInteger left = Exact(viewport.MinimumX);
        BigInteger bottom = Exact(viewport.MinimumY);
        BigInteger width = Exact(viewport.MaximumX) - left;
        BigInteger height = Exact(viewport.MaximumY) - bottom;
        BigInteger x = Exact(a.X) - left;
        BigInteger y = Exact(a.Y!.Value) - bottom;
        BigInteger dx = Exact(b.X) - Exact(a.X);
        BigInteger dy = Exact(b.Y!.Value) - Exact(a.Y.Value);
        BigInteger lo = 0, loDenominator = 1, hi = 1, hiDenominator = 1;
        if (!Clip(-dx, x) || !Clip(dx, width - x) || !Clip(-dy, y) || !Clip(dy, height - y))
        {
            return null;
        }

        return new(Project(lo, loDenominator), Project(hi, hiDenominator));

        bool Clip(BigInteger p, BigInteger q)
        {
            if (p.IsZero)
            {
                return q.Sign >= 0;
            }

            if (p.Sign < 0)
            {
                if ((-q * loDenominator) > (lo * -p))
                {
                    lo = -q;
                    loDenominator = -p;
                }
            }
            else if ((q * hiDenominator) < (hi * p))
            {
                hi = q;
                hiDenominator = p;
            }

            return (lo * hiDenominator) <= (hi * loDenominator);
        }

        Vector2 Project(BigInteger numerator, BigInteger denominator) => new(
            (float)Ratio((x * denominator) + (dx * numerator), width * denominator),
            (float)Ratio(((height - y) * denominator) - (dy * numerator), height * denominator));
    }

    // Every finite double is an integer multiple of 2^-1074. A shared unit needs no rational reductions.
    private static BigInteger Exact(double value)
    {
        ulong bits = BitConverter.DoubleToUInt64Bits(value);
        int exponent = (int)((bits >> 52) & 0x7ff);
        ulong significand = (bits & 0x000fffffffffffff) | (exponent == 0 ? 0UL : 0x0010000000000000UL);
        BigInteger result = new BigInteger(significand) << Math.Max(0, exponent - 1);
        return (bits >> 63) == 0 ? result : -result;
    }

    private static double Ratio(BigInteger numerator, BigInteger denominator)
    {
        int shift = (int)Math.Max(0, denominator.GetBitLength() - 1022);
        return (double)(numerator >> shift) / (double)(denominator >> shift);
    }
}
