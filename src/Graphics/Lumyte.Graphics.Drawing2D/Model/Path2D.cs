using System.Collections;
using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>An immutable contour snapshot containing lines and quadratic or cubic curves.</summary>
public sealed class Path2D
{
    // Retain the actual maximum. Reconstructing it from min + width can
    // introduce rounding differences when reflecting or scaling an outline.
    private readonly Vector2 _maximum;

    internal Path2D(IEnumerable<PathSegment2D> segments, PathOptimizationHints2D optimizationHints = PathOptimizationHints2D.None)
    {
        if ((optimizationHints & ~(PathOptimizationHints2D.ReuseGeometry | PathOptimizationHints2D.PreferLowPreparationCost)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(optimizationHints));
        }

        PathSegment2D[] snapshot = segments.ToArray();
        Segments = Array.AsReadOnly(snapshot);
        OptimizationHints = optimizationHints;
        float left = float.PositiveInfinity, top = float.PositiveInfinity;
        float right = float.NegativeInfinity, bottom = float.NegativeInfinity;
        foreach (PathSegment2D segment in snapshot)
        {
            int count = segment.Verb == PathVerb2D.Close ? 0 : segment.Verb == PathVerb2D.Cubic ? 3 : segment.Verb == PathVerb2D.Quadratic ? 2 : 1;
            for (int index = 0; index < count; index++)
            {
                Vector2 point = index == 0 ? segment.P0 : index == 1 ? segment.P1 : segment.P2;
                left = Math.Min(left, point.X);
                top = Math.Min(top, point.Y);
                right = Math.Max(right, point.X);
                bottom = Math.Max(bottom, point.Y);
            }
        }

        _maximum = new(right, bottom);
        ControlBounds = float.IsFinite(left) ? new(left, top, right - left, bottom - top) : default;
    }

    private Path2D(Path2D source, Matrix3x2 transform)
    {
        var a = Vector2.Transform(new(source.ControlBounds.X, source.ControlBounds.Y), transform);
        var b = Vector2.Transform(source._maximum, transform);
        ModelValidation2D.Vector(a, nameof(transform));
        ModelValidation2D.Vector(b, nameof(transform));
        var min = Vector2.Min(a, b);
        _maximum = Vector2.Max(a, b);
        ControlBounds = new(min.X, min.Y, _maximum.X - min.X, _maximum.Y - min.Y);
        Segments = new PlacedSegments(source, transform);
        OptimizationHints = source.OptimizationHints;
    }

    /// <summary>Gets the immutable segment sequence.</summary>
    public IReadOnlyList<PathSegment2D> Segments { get; }

    /// <summary>Gets optional workload hints, independent of geometry and paint semantics.</summary>
    public PathOptimizationHints2D OptimizationHints { get; }

    /// <summary>Gets conservative local bounds of endpoints and control points; empty paths return default.</summary>
    public Rect2D ControlBounds { get; }

    // Axis-aligned transforms preserve control point extrema. Never chain views.
    internal Path2D? TryPlace(Matrix3x2 transform)
        => transform.M12 == 0 && transform.M21 == 0 && Segments.Count != 0 && Segments is not PlacedSegments
            ? new Path2D(this, transform) : null;

    internal bool IsPlacementOf(Path2D source, Matrix3x2 transform)
        => Segments is PlacedSegments placed && ReferenceEquals(placed.Source, source) && placed.Transform == transform;

    private sealed class PlacedSegments(Path2D source, Matrix3x2 transform) : IReadOnlyList<PathSegment2D>
    {
        public int Count => Source.Segments.Count;

        internal Path2D Source { get; } = source;

        internal Matrix3x2 Transform { get; } = transform;

        public PathSegment2D this[int index]
        {
            get
            {
                PathSegment2D segment = Source.Segments[index];
                return new(
                    segment.Verb,
                    segment.Verb == PathVerb2D.Close ? default : Vector2.Transform(segment.P0, Transform),
                    segment.Verb is PathVerb2D.Quadratic or PathVerb2D.Cubic ? Vector2.Transform(segment.P1, Transform) : default,
                    segment.Verb == PathVerb2D.Cubic ? Vector2.Transform(segment.P2, Transform) : default);
            }
        }

        public IEnumerator<PathSegment2D> GetEnumerator()
        {
            for (int i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
