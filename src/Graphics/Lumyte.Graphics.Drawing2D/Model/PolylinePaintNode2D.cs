using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>An immutable nearest-centerline arclength gradient, not a stroke tessellation metric.</summary>
/// <param name="Points">Copied ordered nondegenerate polyline vertices.</param>
/// <param name="Stops">Copied normalized color stops.</param>
/// <param name="InterpolateSrgb">Whether colors interpolate in straight-alpha sRGB before decoding.</param>
public sealed record PolylinePaintNode2D(IReadOnlyList<Vector2> Points, IReadOnlyList<ColorStop2D> Stops, bool InterpolateSrgb) : PaintNode2D
{
    /// <summary>Gets optional copied source fractions per vertex, preserving nonuniform/clipped source progress.</summary>
    public IReadOnlyList<double>? SourceProgress { get; init; }
}
