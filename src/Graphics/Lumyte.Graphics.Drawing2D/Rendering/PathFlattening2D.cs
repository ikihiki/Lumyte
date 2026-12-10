using System.Numerics;
using Lumyte.Mathematics.Geometry;

namespace Lumyte.Graphics.Drawing2D;

internal static class PathFlattening2D
{
    internal const int MaximumEdges = 65536;

    internal static List<Contour> Flatten(Path2D path, Matrix3x2 transform, float tessellationPrecision) => Flatten(path, transform, precision: tessellationPrecision);

    internal static List<Contour> Flatten(Path2D path, Matrix3x2 transform, int maximumPoints = MaximumEdges, CancellationToken cancellationToken = default, float precision = 1)
    {
        List<Contour> result = [];
        var sink = new ContourSink { MaximumPoints = maximumPoints, CancellationToken = cancellationToken };
        float scale = MaximumScale(transform) * precision;
        float tolerance = 0.125f / MathF.Max(scale, 0.0001f);
        foreach (PathSegment2D segment in path.Segments)
        {
            if (sink.Current is { Closed: true } && segment.Verb is not PathVerb2D.Move and not PathVerb2D.Close)
            {
                sink.Current = new Contour();
                result.Add(sink.Current);
                sink.Append(sink.Position);
            }

            switch (segment.Verb)
            {
                case PathVerb2D.Move:
                    sink.Current = new Contour();
                    result.Add(sink.Current);
                    sink.Append(segment.P0);
                    break;
                case PathVerb2D.Line:
                    sink.Append(segment.P0);
                    break;
                case PathVerb2D.Quadratic:
                    Geometry2D.AppendFlattenedQuadraticBcl(sink.Position, segment.P0, segment.P1, tolerance, ref sink, 24);
                    break;
                case PathVerb2D.Cubic:
                    Geometry2D.AppendFlattenedCubicBcl(sink.Position, segment.P0, segment.P1, segment.P2, tolerance, ref sink, 24);
                    break;
                case PathVerb2D.Close:
                    sink.Current!.Closed = true;
                    sink.Position = sink.Current.Points[0];
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(path));
            }
        }

        return result;
    }

    internal static List<Vector4> Stroke(List<Contour> contours, StrokeStyle2D style, Matrix3x2 transform, bool analytic = false, float precision = 1)
    {
        List<Vector4> triangles = [];
        float half = style.Width * 0.5f;
        float scale = MaximumScale(transform) * precision;
        int divisions = 8;
        if (!analytic && (style.Cap == LineCap2D.Round || style.Join == LineJoin2D.Round))
        {
            double requiredDivisions = Math.Ceiling(Math.PI / Math.Acos(Math.Clamp(1 - (0.125 / Math.Max((double)half * scale, 0.125)), -1, 1)));
            if (!double.IsFinite(requiredDivisions) || requiredDivisions > 4096)
            {
                throw new NotSupportedException("Stroke round join exceeds the subdivision budget.");
            }

            divisions = Math.Max(8, (int)requiredDivisions);
        }

        foreach (Contour contour in contours)
        {
            List<Vector2> points = [];
            foreach (Vector2 point in contour.Points)
            {
                if (points.Count == 0 || point != points[^1])
                {
                    points.Add(point);
                }
            }

            if (contour.Closed && points.Count > 1 && points[0] == points[^1])
            {
                points.RemoveAt(points.Count - 1);
            }

            if (points.Count < 2)
            {
                if (points.Count == 1 && style.Cap == LineCap2D.Round)
                {
                    Disc(points[0]);
                }
                else if (points.Count == 1 && style.Cap == LineCap2D.Square)
                {
                    Vector2 center = points[0];
                    Triangle(center + new Vector2(-half, -half), center + new Vector2(half, -half), center + new Vector2(half, half));
                    Triangle(center + new Vector2(-half, -half), center + new Vector2(half, half), center + new Vector2(-half, half));
                }

                continue;
            }

            int segments = contour.Closed ? points.Count : points.Count - 1;
            for (int i = 0; i < segments; i++)
            {
                Vector2 a = points[i];
                Vector2 b = points[(i + 1) % points.Count];
                var direction = Vector2.Normalize(b - a);
                Vector2 normal = new Vector2(-direction.Y, direction.X) * half;
                if (!contour.Closed && style.Cap == LineCap2D.Square)
                {
                    if (i == 0)
                    {
                        a -= direction * half;
                    }

                    if (i == segments - 1)
                    {
                        b += direction * half;
                    }
                }

                if (analytic)
                {
                    Segment(a, b, 1);
                }
                else
                {
                    Triangle(a + normal, a - normal, b + normal);
                    Triangle(b + normal, a - normal, b - normal);
                }
            }

            for (int i = contour.Closed ? 0 : 1; i < (contour.Closed ? points.Count : points.Count - 1); i++)
            {
                Vector2 center = points[i];
                var before = Vector2.Normalize(center - points[(i + points.Count - 1) % points.Count]);
                var after = Vector2.Normalize(points[(i + 1) % points.Count] - center);
                if (style.Join == LineJoin2D.Round)
                {
                    Disc(center);
                    continue;
                }

                float turn = Cross(before, after);
                if (MathF.Abs(turn) < 0.000001f)
                {
                    continue;
                }

                float sign = turn > 0 ? -1 : 1;
                Vector2 n0 = new Vector2(-before.Y, before.X) * (half * sign);
                Vector2 n1 = new Vector2(-after.Y, after.X) * (half * sign);
                Vector2 a = center + n0;
                Vector2 b = center + n1;
                if (style.Join == LineJoin2D.Miter)
                {
                    Vector2 miter = a + (before * (Cross(b - a, after) / turn));
                    if (Vector2.Distance(miter, center) <= style.MiterLimit * half)
                    {
                        Triangle(a, miter, center);
                        Triangle(miter, b, center);
                        continue;
                    }
                }

                Triangle(a, b, center);
            }

            if (!contour.Closed && style.Cap == LineCap2D.Round)
            {
                Disc(points[0]);
                Disc(points[^1]);
            }
        }

        return triangles;

        void Triangle(Vector2 a, Vector2 b, Vector2 c)
        {
            if (triangles.Count >= MaximumEdges * 3)
            {
                throw new NotSupportedException("Stroke exceeds the triangle budget.");
            }

            triangles.Add(new(a, 1, 0));
            triangles.Add(new(b, 1, 0));
            triangles.Add(new(c, 1, analytic ? 2 : 0));
        }

        void Disc(Vector2 center)
        {
            if (analytic)
            {
                Segment(center, center, 0);
                return;
            }

            for (int i = 0; i < divisions; i++)
            {
                float a = MathF.Tau * i / divisions;
                float b = MathF.Tau * (i + 1) / divisions;
                Triangle(center, center + (new Vector2(MathF.Cos(a), MathF.Sin(a)) * half), center + (new Vector2(MathF.Cos(b), MathF.Sin(b)) * half));
            }
        }

        void Segment(Vector2 a, Vector2 b, float kind)
        {
            if (triangles.Count >= MaximumEdges * 3)
            {
                throw new NotSupportedException("Stroke exceeds the primitive budget.");
            }

            triangles.Add(new(a.X, a.Y, b.X, b.Y));
            triangles.Add(new(half, 0, 0, 0));
            triangles.Add(new(0, 0, 0, kind));
        }
    }

    internal static float MaximumScale(Matrix3x2 transform)
    {
        double squared = ((double)transform.M11 * transform.M11) + ((double)transform.M12 * transform.M12) + ((double)transform.M21 * transform.M21) + ((double)transform.M22 * transform.M22);
        return (float)Math.Min(float.MaxValue, Math.Sqrt(squared));
    }

    private static float Cross(Vector2 a, Vector2 b) => Vector2.Cross(a, b);

    private struct ContourSink : Geometry2D.IStreamingPointSink
    {
        private int _count;

        internal int MaximumPoints { get; set; }

        internal CancellationToken CancellationToken { get; set; }

        internal Contour? Current { get; set; }

        internal Vector2 Position { get; set; }

        public void Append(Vector2 point)
        {
            CancellationToken.ThrowIfCancellationRequested();
            if (++_count > Math.Min(MaximumEdges, MaximumPoints))
            {
                throw new NotSupportedException(MaximumPoints >= MaximumEdges ? "Path flattening exceeds the 65536 edge budget." : "Path flattening exceeds the precomputation point reservation.");
            }

            Current!.Points.Add(point);
            Position = point;
        }
    }

    internal sealed class Contour
    {
        internal List<Vector2> Points { get; } = [];

        internal bool Closed { get; set; }
    }
}
