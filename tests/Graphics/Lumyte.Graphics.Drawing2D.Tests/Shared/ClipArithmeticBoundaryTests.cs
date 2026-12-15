using System.Numerics;
using System.Runtime.CompilerServices;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Documents why general CPU clip predicates need a shared arithmetic contract.</summary>
public sealed partial class ClipArithmeticBoundaryTests
{
    private static int Winding(Vector2[] points, Vector2 point, bool fused)
    {
        int winding = 0;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 start = points[i];
            Vector2 end = points[(i + 1) % points.Length];
            Vector2 edge = end - start;
            Vector2 delta = point - start;
            float second = SeparateProduct(edge.Y, delta.X);
            float side = fused ? MathF.FusedMultiplyAdd(edge.X, delta.Y, -second) : SeparateProduct(edge.X, delta.Y) - second;
            if (start.Y <= point.Y && end.Y > point.Y && side > 0)
            {
                winding++;
            }

            if (end.Y <= point.Y && start.Y > point.Y && side < 0)
            {
                winding--;
            }
        }

        return winding;
    }

    // A call boundary forces a rounded multiply, independent of the JIT's FMA choices.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float SeparateProduct(float a, float b) => a * b;
}
