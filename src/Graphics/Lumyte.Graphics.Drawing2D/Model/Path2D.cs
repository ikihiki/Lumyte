namespace Lumyte.Graphics.Drawing2D;

/// <summary>An immutable contour snapshot containing lines and quadratic or cubic curves.</summary>
public sealed class Path2D
{
    internal Path2D(IEnumerable<PathSegment2D> segments, PathOptimizationHints2D optimizationHints = PathOptimizationHints2D.None)
    {
        if ((optimizationHints & ~(PathOptimizationHints2D.ReuseGeometry | PathOptimizationHints2D.PreferLowPreparationCost)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(optimizationHints));
        }

        Segments = Array.AsReadOnly(segments.ToArray());
        OptimizationHints = optimizationHints;
        float left = float.PositiveInfinity, top = float.PositiveInfinity;
        float right = float.NegativeInfinity, bottom = float.NegativeInfinity;
        foreach (PathSegment2D segment in Segments)
        {
            int count = segment.Verb == PathVerb2D.Close ? 0 : segment.Verb == PathVerb2D.Cubic ? 3 : segment.Verb == PathVerb2D.Quadratic ? 2 : 1;
            for (int index = 0; index < count; index++)
            {
                System.Numerics.Vector2 point = index == 0 ? segment.P0 : index == 1 ? segment.P1 : segment.P2;
                left = Math.Min(left, point.X);
                top = Math.Min(top, point.Y);
                right = Math.Max(right, point.X);
                bottom = Math.Max(bottom, point.Y);
            }
        }

        ControlBounds = float.IsFinite(left) ? new(left, top, right - left, bottom - top) : default;
    }

    /// <summary>Gets the immutable segment sequence.</summary>
    public IReadOnlyList<PathSegment2D> Segments { get; }

    /// <summary>Gets optional workload hints, independent of geometry and paint semantics.</summary>
    public PathOptimizationHints2D OptimizationHints { get; }

    /// <summary>Gets conservative local bounds of endpoints and control points; empty paths return default.</summary>
    public Rect2D ControlBounds { get; }
}
