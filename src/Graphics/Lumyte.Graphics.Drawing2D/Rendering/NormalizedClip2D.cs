using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Geometry;
using Edge = Lumyte.Mathematics.Geometry.Segment2D<double>;
using Point = Lumyte.Mathematics.Geometry.Point2D<double>;

namespace Lumyte.Graphics.Drawing2D;

internal enum NormalizedClipKind2D
{
    None,
    Empty,
    Scissor,
    Analytic,
    SampleMask,
    Vector,
}

internal sealed record NormalizedClip2D(NormalizedClipKind2D Kind, ScissorRect Bounds, Vector4 Samples, Vector4[] Mask)
{
    internal static NormalizedClip2D Create(IReadOnlyList<ClipElement2D> elements, DrawingTargetInfo2D target, bool pixelSpace = false)
    {
        const int MaximumMaskPixels = 1048576;
        const long MaximumSampleEdges = 268435456;
        uint width = target.Description.Width, height = target.Description.Height;
        if (elements.Count > 4096)
        {
            throw new NotSupportedException("Clip normalization exceeds the 4096 captured element budget.");
        }

        ScissorRect full = new(0, 0, width, height);
        if (elements.Count == 0)
        {
            return new(NormalizedClipKind2D.None, full, default, []);
        }

        if (width > 32768 || height > 32768)
        {
            throw new NotSupportedException("Clip normalization requires target dimensions at most 32768.");
        }

        if (target.RetainVectorClips && !pixelSpace)
        {
            return CreateVector(elements, target, full);
        }

        Matrix3x2 pixels = Matrix3x2.CreateScale(target.PixelScale) * Matrix3x2.CreateTranslation(-target.PixelOrigin);
        List<(Edge[] Edges, FillRule2D Rule, int Group)> paths = [];
        List<(Edge Edge, int Direction)[]> owners = [];
        int group = -1;
        Bounds2D<double> groupBounds = Bounds2D<double>.Empty;
        Bounds2D<double> clipBounds = new(0, 0, width, height);
        bool rectangles = true;
        Bounds2D<double> rectangleBounds = clipBounds;
        long edgeCount = 0;
        for (int elementIndex = 0; elementIndex < elements.Count; elementIndex++)
        {
            ClipElement2D element = elements[elementIndex];
            if (!element.UnionWithPrevious)
            {
                if (group >= 0)
                {
                    clipBounds = clipBounds.Intersect(groupBounds);
                }

                group++;
                groupBounds = Bounds2D<double>.Empty;
            }

            bool unionMember = element.UnionWithPrevious
                || (elementIndex + 1 < elements.Count && elements[elementIndex + 1].UnionWithPrevious);
            if (unionMember && element.IsOwnership)
            {
                throw new NotSupportedException("Ownership clips cannot participate in unions.");
            }

            Matrix3x2 transform = pixelSpace ? element.Transform : element.Transform * pixels;
            if (!Matrix3x2.Invert(transform, out Matrix3x2 inverse) || !Finite(inverse))
            {
                if (unionMember)
                {
                    rectangles = false;
                    paths.Add(([], element.Rule, group));
                    continue;
                }

                return new(NormalizedClipKind2D.Empty, default, default, []);
            }

            if (element.IsOwnership && element.Path.Segments.Count == 5)
            {
                // Public ownership rectangles can be degenerate; the ordinary
                // AA rectangle fast-path deliberately recognizes only positive area.
                Vector2 first = element.Path.Segments[0].P0;
                Vector2 opposite = element.Path.Segments[2].P0;
                if (first.X == opposite.X || first.Y == opposite.Y)
                {
                    return new(NormalizedClipKind2D.Empty, default, default, []);
                }
            }

            Rect2D rect = default;
            bool rectangle = !unionMember && DrawingProgram2D.TryRectangle(element.Path, out rect)
                && transform.M12 == 0 && transform.M21 == 0;
            if (element.IsOwnership)
            {
                IReadOnlyList<PathSegment2D> segments = element.Path.Segments;
                rectangle = segments.Count == 5 && segments[0].Verb == PathVerb2D.Move
                    && segments[1].Verb == PathVerb2D.Line && segments[2].Verb == PathVerb2D.Line
                    && segments[3].Verb == PathVerb2D.Line && segments[4].Verb == PathVerb2D.Close
                    && segments[0].P0.Y == segments[1].P0.Y && segments[1].P0.X == segments[2].P0.X
                    && segments[2].P0.Y == segments[3].P0.Y && segments[3].P0.X == segments[0].P0.X;
            }

            if (element.IsOwnership && !rectangle)
            {
                throw new NotSupportedException("Ownership clips require a captured rectangular path.");
            }

            if (element.IsOwnership && (transform.M12 != 0 || transform.M21 != 0))
            {
                Vector2 minimum = element.Path.Segments[0].P0;
                Vector2 maximum = element.Path.Segments[2].P0;
                Bounds2D<double> ownerBounds = Bounds2D<double>.Empty;
                var corners = new List<Point>(4);
                foreach (Vector2 corner in new Vector2[] { minimum, new(maximum.X, minimum.Y), maximum, new(minimum.X, maximum.Y) })
                {
                    Point point = Transform(corner, transform);
                    corners.Add(point);
                    ownerBounds = new(Math.Min(ownerBounds.Left, point.X), Math.Min(ownerBounds.Top, point.Y), Math.Max(ownerBounds.Right, point.X), Math.Max(ownerBounds.Bottom, point.Y));
                }

                if (edgeCount > PathFlattening2D.MaximumEdges - 4)
                {
                    throw new NotSupportedException("Ownership normalization exceeds the aggregate predicate budget.");
                }

                // Evaluate the shared transformed endpoints directly: no inverse rounding at ownership seams.
                edgeCount += 4;
                var ownerEdges = new (Edge Edge, int Direction)[4];
                for (int index = 0; index < 4; index++)
                {
                    Point a = corners[index], b = corners[(index + 1) % 4];
                    bool reverse = a.Y > b.Y || (a.Y == b.Y && a.X > b.X);
                    ownerEdges[index] = (reverse ? new(b, a) : new(a, b), reverse ? -1 : 1);
                }

                owners.Add(ownerEdges);
                rectangles = false;
                groupBounds = groupBounds.Union(ownerBounds);
                continue;
            }

            rectangles &= rectangle;
            if (rectangle)
            {
                Vector2 minimum = element.IsOwnership ? element.Path.Segments[0].P0 : new(rect.X, rect.Y);
                Vector2 maximum = element.IsOwnership ? element.Path.Segments[2].P0 : new(rect.X + rect.Width, rect.Y + rect.Height);
                Point a = Transform(new(minimum.X, minimum.Y), transform);
                Point b = Transform(new(maximum.X, maximum.Y), transform);
                (double Left, double Top, double Right, double Bottom) rectangleEdges = Geometry2D.EncloseBoundsEdges((a.X, a.Y, a.X, a.Y), (b.X, b.Y, b.X, b.Y));
                if (element.IsOwnership)
                {
                    // Quantize only the ownership predicate, never geometry. These integer
                    // bounds retain every AA sample of exactly one adjacent owner.
                    rectangleEdges = (CenterIndex(rectangleEdges.Left, width), CenterIndex(rectangleEdges.Top, height),
                        CenterIndex(rectangleEdges.Right, width), CenterIndex(rectangleEdges.Bottom, height));
                }

                groupBounds = new(0, 0, width, height);
                rectangleBounds = rectangleBounds.Intersect(new(rectangleEdges.Left, rectangleEdges.Top, rectangleEdges.Right, rectangleEdges.Bottom));
                continue;
            }

            List<Edge> edges = [];
            Bounds2D<double> pathBounds = Bounds2D<double>.Empty;
            foreach (PathFlattening2D.Contour contour in PathFlattening2D.Flatten(element.Path, transform))
            {
                for (int i = 0; i < contour.Points.Count; i++)
                {
                    Point a = Transform(contour.Points[i], transform);
                    Point b = Transform(contour.Points[(i + 1) % contour.Points.Count], transform);
                    if (a != b)
                    {
                        if (edgeCount + edges.Count >= PathFlattening2D.MaximumEdges)
                        {
                            throw new NotSupportedException("Clip normalization exceeds the 65536 aggregate edge budget.");
                        }

                        (double Left, double Top, double Right, double Bottom) edgeBounds = Geometry2D.EncloseBoundsEdges((a.X, a.Y, a.X, a.Y), (b.X, b.Y, b.X, b.Y));
                        (double Left, double Top, double Right, double Bottom) enclosed = Geometry2D.EncloseBoundsEdges((pathBounds.Left, pathBounds.Top, pathBounds.Right, pathBounds.Bottom), edgeBounds);
                        pathBounds = new(enclosed.Left, enclosed.Top, enclosed.Right, enclosed.Bottom);
                        edges.Add(new(a, b));
                    }
                }
            }

            groupBounds = groupBounds.Union(pathBounds);
            paths.Add((edges.ToArray(), element.Rule, group));
            edgeCount = checked(edgeCount + edges.Count);
        }

        clipBounds = clipBounds.Intersect(groupBounds).Intersect(rectangleBounds);
        (double left, double top, double right, double bottom) = clipBounds;
        if (right <= left || bottom <= top)
        {
            return new(NormalizedClipKind2D.Empty, default, default, []);
        }

        if (rectangles)
        {
            int x0 = SampleIndex(left, width), y0 = SampleIndex(top, height);
            int x1 = SampleIndex(right, width), y1 = SampleIndex(bottom, height);
            if (x1 <= x0 || y1 <= y0)
            {
                return new(NormalizedClipKind2D.Empty, default, default, []);
            }

            ScissorRect bounds = new((uint)(x0 / 4), (uint)(y0 / 4), (uint)(((x1 + 3) / 4) - (x0 / 4)), (uint)(((y1 + 3) / 4) - (y0 / 4)));
            NormalizedClipKind2D kind = (x0 | y0 | x1 | y1) % 4 == 0
                ? bounds == full ? NormalizedClipKind2D.None : NormalizedClipKind2D.Scissor : NormalizedClipKind2D.Analytic;
            return new(kind, bounds, new(x0, y0, x1, y1), []);
        }

        uint x = (uint)Math.Clamp(Math.Floor(left), 0, width);
        uint y = (uint)Math.Clamp(Math.Floor(top), 0, height);
        uint endX = (uint)Math.Clamp(Math.Ceiling(right), x, width);
        uint endY = (uint)Math.Clamp(Math.Ceiling(bottom), y, height);
        int maskWidth = checked((int)(endX - x)), maskHeight = checked((int)(endY - y));
        long area = (long)maskWidth * maskHeight;
        if (area > MaximumMaskPixels || checked(area * 16 * (edgeCount + 1)) > MaximumSampleEdges)
        {
            throw new NotSupportedException("Normalized clip exceeds the 1048576 pixel or 268435456 sample-edge budget.");
        }

        var mask = new Vector4[(int)((area + 3) / 4)];
        bool any = false, all = true;

        // On a fixed sample row each directed edge's exact FMA side predicate is
        // monotone in X. Binary-search its transition using that same predicate,
        // then accumulate signed intervals. No rounded intersection/division.
        // Rounded subtraction and FMA are monotone: for either edge direction
        // the strict signed contribution is a prefix, including rounding plateaus.
        // Float-origin transformed coordinates keep both FMA intermediates finite.
        // Keep the original conservative sample-edge admission above unchanged.
        int sampleWidth = checked(maskWidth * 4);
        int[] deltas = new int[sampleWidth + 1];
        bool[] covered = new bool[sampleWidth];
        bool[] unionCovered = new bool[sampleWidth];
        bool[] owned = new bool[maskWidth];
        for (int row = 0; row < maskHeight; row++)
        {
            for (int column = 0; column < maskWidth; column++)
            {
                bool inside = true;
                foreach ((Edge Edge, int Direction)[] owner in owners)
                {
                    int winding = 0;
                    foreach ((Edge edge, int direction) in owner)
                    {
                        winding += direction * Geometry2D.GetWindingContributionFused(edge.Start.X, edge.Start.Y, edge.End.X, edge.End.Y, x + column + 0.5, y + row + 0.5);
                    }

                    if (winding == 0)
                    {
                        inside = false;
                        break;
                    }
                }

                owned[column] = inside;
            }

            for (int sy = 0; sy < 4; sy++)
            {
                double sampleY = y + row + ((sy + 0.5) / 4);
                for (int sampleX = 0; sampleX < sampleWidth; sampleX++)
                {
                    covered[sampleX] = owned[sampleX / 4] && rectangleBounds.Contains(x + ((sampleX + 0.5) / 4), sampleY);
                }

                int activeGroup = -1;
                Array.Clear(unionCovered);
                foreach ((Edge[] edges, FillRule2D rule, int pathGroup) in paths)
                {
                    if (activeGroup != pathGroup)
                    {
                        if (activeGroup >= 0)
                        {
                            for (int sx = 0; sx < sampleWidth; sx++)
                            {
                                covered[sx] &= unionCovered[sx];
                            }
                        }

                        Array.Clear(unionCovered);
                        activeGroup = pathGroup;
                    }

                    Array.Clear(deltas);
                    foreach (Edge edge in edges)
                    {
                        int direction = edge.Start.Y <= sampleY && edge.End.Y > sampleY ? 1
                            : edge.End.Y <= sampleY && edge.Start.Y > sampleY ? -1 : 0;
                        if (direction == 0)
                        {
                            continue;
                        }

                        int low = 0, high = sampleWidth;
                        while (low < high)
                        {
                            int middle = low + ((high - low) / 2);
                            double sampleX = x + ((middle + 0.5) / 4);
                            int contribution = Geometry2D.GetWindingContributionFused(edge.Start.X, edge.Start.Y, edge.End.X, edge.End.Y, sampleX, sampleY);
                            if (contribution != 0)
                            {
                                low = middle + 1;
                            }
                            else
                            {
                                high = middle;
                            }
                        }

                        deltas[0] += direction;
                        deltas[low] -= direction;
                    }

                    int winding = 0;
                    for (int sampleX = 0; sampleX < sampleWidth; sampleX++)
                    {
                        winding += deltas[sampleX];
                        unionCovered[sampleX] |= rule == FillRule2D.NonZero ? winding != 0 : (winding & 1) != 0;
                    }
                }

                if (activeGroup >= 0)
                {
                    for (int sx = 0; sx < sampleWidth; sx++)
                    {
                        covered[sx] &= unionCovered[sx];
                    }
                }

                for (int column = 0; column < maskWidth; column++)
                {
                    uint bits = 0;
                    for (int sx = 0; sx < 4; sx++)
                    {
                        if (covered[(column * 4) + sx])
                        {
                            bits |= 1u << ((sy * 4) + sx);
                        }
                    }

                    int index = (row * maskWidth) + column;
                    Vector4 vector = mask[index / 4];
                    vector[index % 4] = (uint)vector[index % 4] | bits;
                    mask[index / 4] = vector;
                }
            }
        }

        for (int index = 0; index < area; index++)
        {
            uint bits = (uint)mask[index / 4][index % 4];
            any |= bits != 0;
            all &= bits == 65535;
        }

        ScissorRect maskBounds = new(x, y, (uint)maskWidth, (uint)maskHeight);
        if (!any)
        {
            return new(NormalizedClipKind2D.Empty, default, default, []);
        }

        if (all)
        {
            return new(maskBounds == full ? NormalizedClipKind2D.None : NormalizedClipKind2D.Scissor, maskBounds, default, []);
        }

        return new(NormalizedClipKind2D.SampleMask, maskBounds, default, mask);
    }

    private static NormalizedClip2D CreateVector(IReadOnlyList<ClipElement2D> elements, DrawingTargetInfo2D target, ScissorRect full)
    {
        var data = new List<Vector4> { new(elements.Count, 0, 0, 0) };
        Matrix3x2 pixels = Matrix3x2.CreateScale(target.PixelScale) * Matrix3x2.CreateTranslation(-target.PixelOrigin);
        int total = 0;
        foreach (ClipElement2D element in elements)
        {
            if (element.IsOwnership)
            {
                throw new NotSupportedException("Canonical clips do not reinterpret device pixel ownership predicates.");
            }

            Matrix3x2 transform = element.Transform * pixels;
            int header = data.Count;
            data.Add(default);
            int count = 0;
            foreach (PathFlattening2D.Contour contour in PathFlattening2D.Flatten(element.Path, transform, element.IsDeviceSpace ? 1 : target.TessellationPrecision))
            {
                for (int i = 0; i < contour.Points.Count; i++)
                {
                    var a = Vector2.Transform(contour.Points[i], transform);
                    var b = Vector2.Transform(contour.Points[(i + 1) % contour.Points.Count], transform);
                    if (a == b)
                    {
                        continue;
                    }

                    if (++total > PathFlattening2D.MaximumEdges)
                    {
                        throw new NotSupportedException("Clip normalization exceeds the 65536 aggregate edge budget.");
                    }

                    ModelValidation2D.Finite(a.X, nameof(elements));
                    ModelValidation2D.Finite(a.Y, nameof(elements));
                    ModelValidation2D.Finite(b.X, nameof(elements));
                    ModelValidation2D.Finite(b.Y, nameof(elements));
                    data.Add(new(a.X, a.Y, b.X, b.Y));
                    count++;
                }
            }

            data[header] = new(count, (uint)element.Rule, element.UnionWithPrevious ? 1 : 0, element.IsDeviceSpace ? 1 : 0);
        }

        return new(NormalizedClipKind2D.Vector, full, default, data.ToArray());
    }

    private static int CenterIndex(double edge, uint extent) => (int)Math.Clamp(Math.Ceiling(edge - 0.5), 0, extent);

    private static int SampleIndex(double edge, uint extent) => (int)Math.Clamp(Math.Ceiling((edge * 4) - 0.5), 0, extent * 4);

    private static bool Finite(Matrix3x2 m) => float.IsFinite(m.M11) && float.IsFinite(m.M12) && float.IsFinite(m.M21)
        && float.IsFinite(m.M22) && float.IsFinite(m.M31) && float.IsFinite(m.M32);

    private static Point Transform(Vector2 p, Matrix3x2 m)
    {
        try
        {
            return Geometry2D.TransformAffineFused(new Point(p.X, p.Y), m);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new NotSupportedException("Clip normalization requires finite transformed coordinates.", exception);
        }
    }
}
