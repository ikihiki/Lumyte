#nullable enable
// Copyright (c) SeasonEngine and contributors.
// Licensed under the MIT License.
// https://github.com/SeasonRealms/SeasonMSDF

using Season.MSDF;
using Range = Season.MSDF.Range;

namespace Lumyte.Graphics.Text.DistanceFields.Managed;

/// <summary>
/// Finds the distance between a point and a Shape using the specified distance metric.
/// Maintains an internal edge cache for efficient sequential queries.
/// Mirrors msdfgen's ShapeDistanceFinder template class family.
/// </summary>
internal class ShapeDistanceFinder
{
    /// <summary>Specifies which distance metric to compute.</summary>
    public enum DistanceMode
    {
        TrueDistance,             // SDF - exact distance
        PerpendicularDistance,    // PSDF - perpendicular distance
        MultiDistance,            // MSDF - per-channel perpendicular distance
        MultiAndTrueDistance      // MTSDF - per-channel plus alpha true distance
    }

    private readonly Shape _shape;
    private readonly EdgeCache[] _caches;
    private readonly double[] _contourL;
    private readonly double[] _contourB;
    private readonly double[] _contourR;
    private readonly double[] _contourT;
    private int _cacheIndex;
    private readonly int[] _windings;
    private SelectorWorkspace<TrueDistanceSelector>? _true;
    private SelectorWorkspace<PerpendicularDistanceSelector>? _perpendicular;
    private SelectorWorkspace<MultiDistanceSelector>? _multi;
    private SelectorWorkspace<MultiAndTrueDistanceSelector>? _multiAndTrue;

    public ShapeDistanceFinder(Shape shape)
    {
        _shape = shape;
        _caches = new EdgeCache[shape.EdgeCount()];

        int n = shape.Contours.Count;
        _windings = new int[n];
        _contourL = new double[n];
        _contourB = new double[n];
        _contourR = new double[n];
        _contourT = new double[n];
        for (int i = 0; i < n; i++)
        {
            _windings[i] = shape.Contours[i].Winding();
            _contourL[i] = double.PositiveInfinity;
            _contourB[i] = double.PositiveInfinity;
            _contourR[i] = double.NegativeInfinity;
            _contourT[i] = double.NegativeInfinity;
            shape.Contours[i].Bound(ref _contourL[i], ref _contourB[i], ref _contourR[i], ref _contourT[i]);
        }
    }

    // --- Public entry points ---

    /// <summary>Computes the signed distance (true or perpendicular) for SDF/PSDF output.</summary>
    public double ComputeDistance(Vector2 origin, DistanceMode mode = DistanceMode.TrueDistance, bool overlapSupport = false)
    {
        _cacheIndex = 0;
        if (mode == DistanceMode.PerpendicularDistance)
            return ComputePerpendicular(origin, overlapSupport);
        return ComputeTrue(origin, overlapSupport);
    }

    /// <summary>Computes per-channel distances for MSDF output.</summary>
    public MultiDistance ComputeMultiDistance(Vector2 origin, bool overlapSupport = false)
    {
        _cacheIndex = 0;
        return ComputeMulti(origin, overlapSupport);
    }

    /// <summary>Computes per-channel distances with alpha true-distance for MTSDF output.</summary>
    public MultiAndTrueDistance ComputeMultiAndTrueDistance(Vector2 origin, bool overlapSupport = false)
    {
        _cacheIndex = 0;
        return ComputeMultiAndTrue(origin, overlapSupport);
    }

    // --- Internal implementations ---

    private double ComputeTrue(Vector2 origin, bool overlapSupport)
    {
        var workspace = _true ??= new SelectorWorkspace<TrueDistanceSelector>(_shape.Contours.Count);
        var combinedSelector = workspace.Combined;
        combinedSelector.Reset(origin);

        if (!overlapSupport)
        {
            IterateAllEdges(origin, ref combinedSelector);
            return combinedSelector.Distance;
        }

        // Overlapping contour support
        int[] windings = _windings;
        var perContourSelectors = ResetSelectors(workspace.Contours, origin);

        IteratePerContour<TrueDistanceSelector>(origin, perContourSelectors);

        return CombineOverlappingDouble(origin, perContourSelectors, windings,
            ref combinedSelector, static s => s.Distance, workspace.Inner, workspace.Outer);
    }

    private double ComputePerpendicular(Vector2 origin, bool overlapSupport)
    {
        var workspace = _perpendicular ??= new SelectorWorkspace<PerpendicularDistanceSelector>(_shape.Contours.Count);
        var combinedSelector = workspace.Combined;
        combinedSelector.Reset(origin);

        if (!overlapSupport)
        {
            IterateAllEdges(origin, ref combinedSelector);
            return combinedSelector.Distance;
        }

        var perContourSelectors = ResetSelectors(workspace.Contours, origin);
        int[] windings = _windings;

        IteratePerContour<PerpendicularDistanceSelector>(origin, perContourSelectors);

        return CombineOverlappingDouble(origin, perContourSelectors, windings,
            ref combinedSelector, static s => s.Distance, workspace.Inner, workspace.Outer);
    }

    private MultiDistance ComputeMulti(Vector2 origin, bool overlapSupport)
    {
        var workspace = _multi ??= new SelectorWorkspace<MultiDistanceSelector>(_shape.Contours.Count);
        var combinedSelector = workspace.Combined;
        combinedSelector.Reset(origin);

        if (!overlapSupport)
        {
            IterateAllEdges(origin, ref combinedSelector);
            return combinedSelector.Distance;
        }

        var perContourSelectors = ResetSelectors(workspace.Contours, origin);
        int[] windings = _windings;

        IteratePerContour<MultiDistanceSelector>(origin, perContourSelectors);

        return CombineOverlappingMulti(origin, perContourSelectors, windings,
            ref combinedSelector, static s => s.Distance, workspace.Inner, workspace.Outer);
    }

    private MultiAndTrueDistance ComputeMultiAndTrue(Vector2 origin, bool overlapSupport)
    {
        var workspace = _multiAndTrue ??= new SelectorWorkspace<MultiAndTrueDistanceSelector>(_shape.Contours.Count);
        var combinedSelector = workspace.Combined;
        combinedSelector.Reset(origin);

        if (!overlapSupport)
        {
            IterateAllEdges(origin, ref combinedSelector);
            return combinedSelector.Distance;
        }

        var perContourSelectors = ResetSelectors(workspace.Contours, origin);
        int[] windings = _windings;

        IteratePerContour<MultiAndTrueDistanceSelector>(origin, perContourSelectors);

        return CombineOverlappingMultiAndTrue(origin, perContourSelectors, windings,
            ref combinedSelector, static s => s.Distance, workspace.Inner, workspace.Outer);
    }

    // --- Edge iteration ---

    private void IterateAllEdges<TSelector>(Vector2 origin, ref TSelector selector)
        where TSelector : IEdgeSelectorAccessor
    {
        foreach (var contour in _shape.Contours)
        {
            if (contour.Edges.Count == 0) continue;

            int edgeCount = contour.Edges.Count;
            EdgeSegment? prevEdge = edgeCount >= 2
                ? contour.Edges[edgeCount - 2].EdgeSegment
                : contour.Edges[0].EdgeSegment;
            EdgeSegment? curEdge = contour.Edges[^1].EdgeSegment;

            for (int i = 0; i < edgeCount; i++)
            {
                EdgeSegment? nextEdge = contour.Edges[i].EdgeSegment;
                ref EdgeCache cache = ref _caches[_cacheIndex++];
                selector.AddEdge(ref cache, prevEdge, curEdge, nextEdge);
                prevEdge = curEdge;
                curEdge = nextEdge;
            }
        }
    }

    private static List<TSelector> ResetSelectors<TSelector>(List<TSelector> selectors, Vector2 origin)
        where TSelector : IEdgeSelectorAccessor
    {
        foreach (var selector in selectors)
            selector.Reset(origin);
        return selectors;
    }

    private void IteratePerContour<TSelector>(Vector2 origin, List<TSelector> selectors)
        where TSelector : IEdgeSelectorAccessor
    {
        int contourIdx = 0;
        foreach (var contour in _shape.Contours)
        {
            if (contour.Edges.Count == 0) { contourIdx++; continue; }

            var selector = selectors[contourIdx];
            int edgeCount = contour.Edges.Count;
            EdgeSegment? prevEdge = edgeCount >= 2
                ? contour.Edges[edgeCount - 2].EdgeSegment
                : contour.Edges[0].EdgeSegment;
            EdgeSegment? curEdge = contour.Edges[^1].EdgeSegment;

            for (int i = 0; i < edgeCount; i++)
            {
                EdgeSegment? nextEdge = contour.Edges[i].EdgeSegment;
                ref EdgeCache cache = ref _caches[_cacheIndex++];
                selector.AddEdge(ref cache, prevEdge, curEdge, nextEdge);
                prevEdge = curEdge;
                curEdge = nextEdge;
            }
            contourIdx++;
        }
    }

    /// <summary>
    /// Bounding-box-based sign correction for per-contour scalar distances.
    /// The interior of a simple closed contour must lie within its bounding box,
    /// so any point outside the bounding box must also be outside the contour.
    /// However, per-edge signed distance can sometimes report a positive sign for
    /// an exterior point near a convex corner cap
    /// (both adjacent edges produce nearly equal opposite signs, and the positive
    /// one wins by a small margin), which can cause the overlap combiner to
    /// incorrectly treat the contour as containing the query point and produce
    /// filled-block artifacts. For points outside the bounding box, this code
    /// forces the exterior sign based on winding direction (w > 0 -> negative,
    /// w &lt; 0 -> positive), eliminating only false positives.
    /// </summary>
    private double CorrectedScalar(int contourIndex, Vector2 p, double d)
    {
        if (contourIndex < 0 || contourIndex >= _contourL.Length)
            return d;
        if (p.X < _contourL[contourIndex] || p.X > _contourR[contourIndex] ||
            p.Y < _contourB[contourIndex] || p.Y > _contourT[contourIndex])
        {
            int w = _windings[contourIndex];
            if (w > 0) return -Math.Abs(d);
            if (w < 0) return Math.Abs(d);
        }
        return d;
    }

    // --- Overlap combining (double distance) ---

    private double CombineOverlappingDouble<TSelector>(Vector2 origin, List<TSelector> selectors, int[] windings,
        ref TSelector combined, Func<TSelector, double> getDist, TSelector inner, TSelector outer)
        where TSelector : IEdgeSelectorAccessor, new()
    {
        int n = selectors.Count;
        combined.Reset(origin);
        inner.Reset(origin);
        outer.Reset(origin);

        for (int i = 0; i < n; i++)
        {
            double d = CorrectedScalar(i, origin, getDist(selectors[i]));
            combined.Merge(selectors[i]);
            if (windings[i] > 0 && d >= 0) inner.Merge(selectors[i]);
            if (windings[i] < 0 && d <= 0) outer.Merge(selectors[i]);
        }

        double shapeDist = getDist(combined);
        double innerDist = getDist(inner);
        double outerDist = getDist(outer);

        double distance;
        int winding;

        if (innerDist >= 0 && Math.Abs(innerDist) <= Math.Abs(outerDist))
        {
            distance = innerDist;
            winding = 1;
            for (int i = 0; i < n; i++)
                if (windings[i] > 0)
                {
                    double d = CorrectedScalar(i, origin, getDist(selectors[i]));
                    if (Math.Abs(d) < Math.Abs(outerDist) && d > distance)
                        distance = d;
                }
        }
        else if (outerDist <= 0 && Math.Abs(outerDist) < Math.Abs(innerDist))
        {
            distance = outerDist;
            winding = -1;
            for (int i = 0; i < n; i++)
                if (windings[i] < 0)
                {
                    double d = CorrectedScalar(i, origin, getDist(selectors[i]));
                    if (Math.Abs(d) < Math.Abs(innerDist) && d < distance)
                        distance = d;
                }
        }
        else
            return shapeDist;

        for (int i = 0; i < n; i++)
            if (windings[i] != winding)
            {
                double d = CorrectedScalar(i, origin, getDist(selectors[i]));
                if (d * distance >= 0 && Math.Abs(d) < Math.Abs(distance))
                    distance = d;
            }

        return distance == shapeDist ? shapeDist : distance;
    }

    // --- Overlap combining (MultiDistance) ---

    private MultiDistance CombineOverlappingMulti<TSelector>(Vector2 origin, List<TSelector> selectors, int[] windings,
        ref TSelector combined, Func<TSelector, MultiDistance> getDist, TSelector inner, TSelector outer)
        where TSelector : IEdgeSelectorAccessor, new()
    {
        int n = selectors.Count;
        combined.Reset(origin);
        inner.Reset(origin);
        outer.Reset(origin);

        for (int i = 0; i < n; i++)
        {
            double d = CorrectedScalar(i, origin, Resolve(getDist(selectors[i])));
            combined.Merge(selectors[i]);
            if (windings[i] > 0 && d >= 0) inner.Merge(selectors[i]);
            if (windings[i] < 0 && d <= 0) outer.Merge(selectors[i]);
        }

        MultiDistance shapeDist = getDist(combined);
        MultiDistance innerDist = getDist(inner);
        MultiDistance outerDist = getDist(outer);
        double innerScalar = Resolve(innerDist);
        double outerScalar = Resolve(outerDist);

        MultiDistance distance;
        int winding;

        if (innerScalar >= 0 && Math.Abs(innerScalar) <= Math.Abs(outerScalar))
        {
            distance = innerDist;
            winding = 1;
            for (int i = 0; i < n; i++)
                if (windings[i] > 0)
                {
                    MultiDistance d = getDist(selectors[i]);
                    double dr = CorrectedScalar(i, origin, Resolve(d));
                    if (Math.Abs(dr) < Math.Abs(outerScalar) && dr > Resolve(distance))
                        distance = d;
                }
        }
        else if (outerScalar <= 0 && Math.Abs(outerScalar) < Math.Abs(innerScalar))
        {
            distance = outerDist;
            winding = -1;
            for (int i = 0; i < n; i++)
                if (windings[i] < 0)
                {
                    MultiDistance d = getDist(selectors[i]);
                    double dr = CorrectedScalar(i, origin, Resolve(d));
                    if (Math.Abs(dr) < Math.Abs(innerScalar) && dr < Resolve(distance))
                        distance = d;
                }
        }
        else
            return shapeDist;

        for (int i = 0; i < n; i++)
            if (windings[i] != winding)
            {
                MultiDistance d = getDist(selectors[i]);
                double dr = CorrectedScalar(i, origin, Resolve(d));
                if (dr * Resolve(distance) >= 0 && Math.Abs(dr) < Math.Abs(Resolve(distance)))
                    distance = d;
            }

        return Resolve(distance) == Resolve(shapeDist) ? shapeDist : distance;
    }

    // --- Overlap combining (MultiAndTrueDistance) ---

    private MultiAndTrueDistance CombineOverlappingMultiAndTrue<TSelector>(Vector2 origin, List<TSelector> selectors, int[] windings,
        ref TSelector combined, Func<TSelector, MultiAndTrueDistance> getDist, TSelector inner, TSelector outer)
        where TSelector : IEdgeSelectorAccessor, new()
    {
        int n = selectors.Count;
        combined.Reset(origin);
        inner.Reset(origin);
        outer.Reset(origin);

        for (int i = 0; i < n; i++)
        {
            double d = CorrectedScalar(i, origin, Resolve(getDist(selectors[i])));
            combined.Merge(selectors[i]);
            if (windings[i] > 0 && d >= 0) inner.Merge(selectors[i]);
            if (windings[i] < 0 && d <= 0) outer.Merge(selectors[i]);
        }

        MultiAndTrueDistance shapeDist = getDist(combined);
        MultiAndTrueDistance innerDist = getDist(inner);
        MultiAndTrueDistance outerDist = getDist(outer);
        double innerScalar = Resolve(innerDist);
        double outerScalar = Resolve(outerDist);

        MultiAndTrueDistance distance;
        int winding;

        if (innerScalar >= 0 && Math.Abs(innerScalar) <= Math.Abs(outerScalar))
        {
            distance = innerDist;
            winding = 1;
            for (int i = 0; i < n; i++)
                if (windings[i] > 0)
                {
                    MultiAndTrueDistance d = getDist(selectors[i]);
                    double dr = CorrectedScalar(i, origin, Resolve(d));
                    if (Math.Abs(dr) < Math.Abs(outerScalar) && dr > Resolve(distance))
                        distance = d;
                }
        }
        else if (outerScalar <= 0 && Math.Abs(outerScalar) < Math.Abs(innerScalar))
        {
            distance = outerDist;
            winding = -1;
            for (int i = 0; i < n; i++)
                if (windings[i] < 0)
                {
                    MultiAndTrueDistance d = getDist(selectors[i]);
                    double dr = CorrectedScalar(i, origin, Resolve(d));
                    if (Math.Abs(dr) < Math.Abs(innerScalar) && dr < Resolve(distance))
                        distance = d;
                }
        }
        else
            return shapeDist;

        for (int i = 0; i < n; i++)
            if (windings[i] != winding)
            {
                MultiAndTrueDistance d = getDist(selectors[i]);
                double dr = CorrectedScalar(i, origin, Resolve(d));
                if (dr * Resolve(distance) >= 0 && Math.Abs(dr) < Math.Abs(Resolve(distance)))
                    distance = d;
            }

        return Resolve(distance) == Resolve(shapeDist) ? shapeDist : distance;
    }

    private static double Resolve(MultiDistance d) => Arithmetic.Median(d.R, d.G, d.B);
    private static double Resolve(MultiAndTrueDistance d) => Arithmetic.Median(d.R, d.G, d.B);
    // Every query begins with the same selector state as upstream construction.
    // Only storage is retained; the edge caches retain their original traversal lifetime.
    private sealed class SelectorWorkspace<T> where T : IEdgeSelectorAccessor, new()
    {
        internal readonly T Combined = new();
        internal readonly T Inner = new();
        internal readonly T Outer = new();
        internal readonly List<T> Contours;

        internal SelectorWorkspace(int count)
        {
            Contours = new List<T>(count);
            for (int i = 0; i < count; i++)
                Contours.Add(new T());
        }
    }
}
