using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Builds immutable paths without allocating GPU resources.</summary>
public sealed class PathBuilder2D
{
    private readonly List<PathSegment2D> _segments = [];
    private bool _hasCurrentPoint;

    /// <summary>Initializes a new instance of the <see cref="PathBuilder2D"/> class.</summary>
    public PathBuilder2D()
    {
    }

    /// <summary>Clears the current contours for reuse without changing previously built paths.</summary>
    public void Clear()
    {
        _segments.Clear();
        _hasCurrentPoint = false;
    }

    /// <summary>Starts a contour at a finite logical point.</summary>
    /// <param name="point">The new contour start.</param>
    public void MoveTo(Vector2 point)
    {
        ModelValidation2D.Vector(point, nameof(point));
        _segments.Add(new PathSegment2D(PathVerb2D.Move, point, default, default));
        _hasCurrentPoint = true;
    }

    /// <summary>Adds a line from the current point.</summary>
    /// <param name="point">The finite endpoint.</param>
    public void LineTo(Vector2 point)
    {
        RequireCurrentPoint();
        ModelValidation2D.Vector(point, nameof(point));
        _segments.Add(new PathSegment2D(PathVerb2D.Line, point, default, default));
    }

    /// <summary>Adds a quadratic curve from the current point.</summary>
    /// <param name="control">The finite control point.</param>
    /// <param name="end">The finite endpoint.</param>
    public void QuadraticTo(Vector2 control, Vector2 end)
    {
        RequireCurrentPoint();
        ModelValidation2D.Vector(control, nameof(control));
        ModelValidation2D.Vector(end, nameof(end));
        _segments.Add(new PathSegment2D(PathVerb2D.Quadratic, control, end, default));
    }

    /// <summary>Adds a cubic curve from the current point.</summary>
    /// <param name="control1">The first finite control point.</param>
    /// <param name="control2">The second finite control point.</param>
    /// <param name="end">The finite endpoint.</param>
    public void CubicTo(Vector2 control1, Vector2 control2, Vector2 end)
    {
        RequireCurrentPoint();
        ModelValidation2D.Vector(control1, nameof(control1));
        ModelValidation2D.Vector(control2, nameof(control2));
        ModelValidation2D.Vector(end, nameof(end));
        _segments.Add(new PathSegment2D(PathVerb2D.Cubic, control1, control2, end));
    }

    /// <summary>Closes the current contour and returns its current point to the contour start.</summary>
    public void Close()
    {
        RequireCurrentPoint();
        _segments.Add(new PathSegment2D(PathVerb2D.Close, default, default, default));
    }

    /// <summary>Appends a closed polygon with quadratic corner rounding, preserving winding and clipping trim distances to half adjacent edges.</summary>
    /// <param name="vertices">Stable finite vertices; repeated closing and adjacent duplicate points are normalized.</param>
    /// <param name="cornerDistance">Nonnegative logical distance trimmed along both edges of each corner, not a circular radius.</param>
    /// <param name="maxVertices">Positive input cap, at most65536.</param>
    /// <param name="cancellationToken">Preparation stop signal; failure or cancellation leaves existing contours unchanged.</param>
    public void AddRoundedPolygon(ReadOnlySpan<Vector2> vertices, float cornerDistance, int maxVertices = 65536, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!float.IsFinite(cornerDistance) || cornerDistance < 0 || maxVertices is < 3 or > 65536 || vertices.Length > maxVertices)
        {
            throw new ArgumentOutOfRangeException(nameof(cornerDistance));
        }

        var points = new List<Vector2>(vertices.Length);
        foreach (Vector2 point in vertices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ModelValidation2D.Vector(point, nameof(vertices));
            if (points.Count == 0 || points[^1] != point)
            {
                points.Add(point);
            }
        }

        if (points.Count > 1 && points[0] == points[^1])
        {
            points.RemoveAt(points.Count - 1);
        }

        if (points.Count < 3)
        {
            throw new ArgumentException("A rounded polygon requires at least three nonadjacent vertices.", nameof(vertices));
        }

        var prepared = new PathBuilder2D();
        for (int index = 0; index < points.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Vector2 current = points[index];
            Vector2 previous = points[(index + points.Count - 1) % points.Count];
            Vector2 next = points[(index + 1) % points.Count];
            double ax = previous.X - (double)current.X;
            double ay = previous.Y - (double)current.Y;
            double bx = next.X - (double)current.X;
            double by = next.Y - (double)current.Y;
            double beforeLength = Math.Sqrt((ax * ax) + (ay * ay));
            double afterLength = Math.Sqrt((bx * bx) + (by * by));
            double trim = Math.Min(cornerDistance, Math.Min(beforeLength, afterLength) / 2);
            var before = new Vector2((float)(current.X + (ax * trim / beforeLength)), (float)(current.Y + (ay * trim / beforeLength)));
            var after = new Vector2((float)(current.X + (bx * trim / afterLength)), (float)(current.Y + (by * trim / afterLength)));
            if (index == 0)
            {
                prepared.MoveTo(before);
            }
            else
            {
                prepared.LineTo(before);
            }

            if (trim == 0)
            {
                prepared.LineTo(after);
            }
            else
            {
                prepared.QuadraticTo(current, after);
            }
        }

        prepared.Close();
        cancellationToken.ThrowIfCancellationRequested();
        _segments.AddRange(prepared._segments);
        _hasCurrentPoint = true;
    }

    /// <summary>Copies the current segments into an independent immutable path.</summary>
    /// <returns>The immutable path.</returns>
    public Path2D Build() => new(_segments);

    /// <summary>Copies the segments into an immutable path with optional workload hints.</summary>
    /// <param name="optimizationHints">Hints which the renderer may ignore; unknown bits are rejected.</param>
    /// <returns>The independent immutable path.</returns>
    public Path2D Build(PathOptimizationHints2D optimizationHints) => new(_segments, optimizationHints);

    private void RequireCurrentPoint()
    {
        if (!_hasCurrentPoint)
        {
            throw new InvalidOperationException("MoveTo must establish a current point first.");
        }
    }
}
