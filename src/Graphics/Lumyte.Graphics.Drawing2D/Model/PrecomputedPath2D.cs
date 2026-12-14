using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

// Immutable local contours, edges and a 2D interval hierarchy. No device objects.
internal sealed class PrecomputedPath2D
{
    private readonly List<Node> _nodes = [];

    internal PrecomputedPath2D(Path2D path, float scale, long budget, CancellationToken cancellationToken)
    {
        Scale = scale;
        if (budget < 512)
        {
            throw new NotSupportedException("Insufficient CPU reservation for geometry analysis.");
        }

        Contours = PathFlattening2D.Flatten(path, Matrix3x2.CreateScale(scale * 64), (int)Math.Min(PathFlattening2D.MaximumEdges, (budget - 256) / 256), cancellationToken);
        var edges = new List<Vector4>();
        foreach (PathFlattening2D.Contour contour in Contours)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int index = 0; index < contour.Points.Count; index++)
            {
                Vector2 a = contour.Points[index], b = contour.Points[(index + 1) % contour.Points.Count];
                if (a != b)
                {
                    edges.Add(new(a, b.X, b.Y));
                }
            }
        }

        Edges = edges.ToArray();
        if (Edges.Length != 0)
        {
            Build(0, Edges.Length);
        }

        Bytes = checked(256L + (Edges.Length * 80L) + (Contours.Sum(contour => (long)contour.Points.Count) * 32) + (Contours.Count * 128L));
    }

    internal float Scale { get; }

    internal Vector4 Bounds => _nodes.Count == 0 ? Vector4.Zero : _nodes[0].Bounds;

    internal List<PathFlattening2D.Contour> Contours { get; }

    internal Vector4[] Edges { get; }

    internal long Bytes { get; }

    internal static float MaximumScale(Matrix3x2 matrix)
    {
        double a = ((double)matrix.M11 * matrix.M11) + ((double)matrix.M12 * matrix.M12);
        double b = ((double)matrix.M21 * matrix.M21) + ((double)matrix.M22 * matrix.M22);
        double cross = ((double)matrix.M11 * matrix.M21) + ((double)matrix.M12 * matrix.M22);
        return (float)Math.Sqrt((a + b + Math.Sqrt(((a - b) * (a - b)) + (4 * cross * cross))) / 2);
    }

    internal bool Supports(Matrix3x2 matrix) => MaximumScale(matrix) <= Scale;

    internal void Candidates(float low, float high, float translation, Matrix3x2 linear, int first, List<uint> output)
    {
        if (_nodes.Count != 0)
        {
            Query(0);
        }

        void Query(int index)
        {
            Node node = _nodes[index];
            Vector4 bounds = node.Bounds;
            float a = bounds.X * linear.M12, b = bounds.Z * linear.M12;
            float c = bounds.Y * linear.M22, d = bounds.W * linear.M22;
            float lower = MathF.Min(a, b) + MathF.Min(c, d) + translation;
            float upper = MathF.Max(a, b) + MathF.Max(c, d) + translation;
            float guard = MathF.Max(0.0001f, (MathF.Abs(lower) + MathF.Abs(upper)) * 0.000001f);
            if (upper + guard <= low || lower - guard >= high)
            {
                return;
            }

            if (node.Count == 0)
            {
                Query(index + 1);
                Query(node.Right);
                return;
            }

            for (int edgeIndex = node.First; edgeIndex < node.First + node.Count; edgeIndex++)
            {
                Vector4 edge = Edges[edgeIndex];
                float y0 = (edge.X * linear.M12) + (edge.Y * linear.M22) + translation;
                float y1 = (edge.Z * linear.M12) + (edge.W * linear.M22) + translation;
                if (MathF.Max(y0, y1) + guard > low && MathF.Min(y0, y1) - guard < high)
                {
                    output.Add((uint)(first + edgeIndex));
                }
            }
        }
    }

    private int Build(int first, int count)
    {
        int result = _nodes.Count;
        _nodes.Add(default);
        Vector4 bounds;
        int right = 0;
        if (count > 8)
        {
            int left = Build(first, count / 2);
            right = Build(first + (count / 2), count - (count / 2));
            Vector4 a = _nodes[left].Bounds, b = _nodes[right].Bounds;
            bounds = new(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Max(a.Z, b.Z), MathF.Max(a.W, b.W));
        }
        else
        {
            bounds = new(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);
            for (int index = first; index < first + count; index++)
            {
                Vector4 edge = Edges[index];
                bounds = new(MathF.Min(bounds.X, MathF.Min(edge.X, edge.Z)), MathF.Min(bounds.Y, MathF.Min(edge.Y, edge.W)), MathF.Max(bounds.Z, MathF.Max(edge.X, edge.Z)), MathF.Max(bounds.W, MathF.Max(edge.Y, edge.W)));
            }
        }

        _nodes[result] = new(bounds, first, count > 8 ? 0 : count, right);
        return result;
    }

    private readonly record struct Node(Vector4 Bounds, int First, int Count, int Right);
}
