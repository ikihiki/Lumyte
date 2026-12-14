using System.Numerics;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Compares canonical geometry adoption against the original clip arithmetic.</summary>
public sealed partial class ClipGeometryIntegrationTests
{
    private static (double X, double Y) Transform(Vector2 p, Matrix3x2 m)
        => (Math.FusedMultiplyAdd(m.M11, p.X, Math.FusedMultiplyAdd(m.M21, p.Y, m.M31)), Math.FusedMultiplyAdd(m.M12, p.X, Math.FusedMultiplyAdd(m.M22, p.Y, m.M32)));
}
