using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

// Segments, round ends and triangular joins form one local coverage union.
internal static class StrokeGeometry2D
{
    internal const uint Analytic = 0x20000000;

    internal static Vector4[] Build(Path2D path, StrokeStyle2D style, Matrix3x2 transform, bool analytic, PrecomputedDrawingContent2D? precomputation = null, float precision = 1, List<Vector4>? scratch = null)
    {
        List<PathFlattening2D.Contour> contours = precomputation?.Find(path, transform)?.Contours ?? PathFlattening2D.Flatten(path, transform, precision);
        return PathFlattening2D.Stroke(contours, style, transform, analytic, precision, scratch).ToArray();
    }
}
