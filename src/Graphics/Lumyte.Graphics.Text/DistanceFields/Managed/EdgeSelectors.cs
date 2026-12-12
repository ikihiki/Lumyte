#nullable enable
// Copyright (c) SeasonEngine and contributors.
// Licensed under the MIT License.
// https://github.com/SeasonRealms/SeasonMSDF

using Season.MSDF;
using Range = Season.MSDF.Range;

namespace Lumyte.Graphics.Text.DistanceFields.Managed;

// Multiplier for delta distance estimation used in edge cache invalidation.
file static class EdgeSelectorParams
{
    public const double DISTANCE_DELTA_FACTOR = 1.001;
}

/// <summary>
/// Common edge cache structure large enough for all selector types.
/// Perpendicular-distance selectors use all fields;
/// true-distance selectors use only Point and AbsDistance.
/// </summary>
internal struct EdgeCache
{
    public Vector2 Point;
    public double AbsDistance;
    public double ADomainDistance, BDomainDistance;
    public double APerpendicularDistance, BPerpendicularDistance;
}

// --- Non-generic accessor interface used by ShapeDistanceFinder ---

/// <summary>Non-generic interface for edge selectors used by ShapeDistanceFinder edge iteration.</summary>
internal interface IEdgeSelectorAccessor
{
    void Reset(Vector2 p);
    void AddEdge(ref EdgeCache cache, EdgeSegment? prevEdge, EdgeSegment? edge, EdgeSegment? nextEdge);
    void Merge(object other);
}

// --- True Distance Selector ---

/// <summary>Selects the nearest edge by its true (exact) distance.</summary>
internal class TrueDistanceSelector : IEdgeSelectorAccessor
{
    private Vector2 _p;
    private SignedDistance _minDistance;

    public TrueDistanceSelector()
    {
        _minDistance = new SignedDistance();
    }

    public void Reset(Vector2 p)
    {
        _minDistance = new SignedDistance();
        _p = p;
    }

    public void AddEdge(ref EdgeCache cache, EdgeSegment? prevEdge, EdgeSegment? edge, EdgeSegment? nextEdge)
    {
        if (edge == null) return;
        double delta = EdgeSelectorParams.DISTANCE_DELTA_FACTOR * (_p - cache.Point).Length();
        if (cache.AbsDistance - delta <= Math.Abs(_minDistance.Distance))
        {
            SignedDistance distance = QuadraticDistance.SignedDistance(edge, _p, out _);
            if (distance < _minDistance)
                _minDistance = distance;
            cache.Point = _p;
            cache.AbsDistance = Math.Abs(distance.Distance);
        }
    }

    public void Merge(object other)
    {
        if (other is TrueDistanceSelector td && td._minDistance < _minDistance)
            _minDistance = td._minDistance;
    }

    public double Distance => _minDistance.Distance;
}

// --- Perpendicular Distance Selector Base ---

/// <summary>
/// Base class for perpendicular distance accumulation.
/// Used as component within PerpendicularDistanceSelector and MultiDistanceSelector.
/// </summary>
internal class PerpendicularDistanceSelectorBase
{
    internal SignedDistance _minTrueDistance;
    internal double _minNegativePerpendicularDistance;
    internal double _minPositivePerpendicularDistance;
    internal EdgeSegment? _nearEdge;
    internal double _nearEdgeParam;

    public PerpendicularDistanceSelectorBase()
    {
        _minTrueDistance = new SignedDistance();
        double absDist = Math.Abs(_minTrueDistance.Distance);
        _minNegativePerpendicularDistance = -absDist;
        _minPositivePerpendicularDistance = absDist;
        _nearEdge = null;
        _nearEdgeParam = 0;
    }

    /// <summary>Checks whether a perpendicular distance is closer than the current best.</summary>
    public static bool GetPerpendicularDistance(ref double distance, Vector2 ep, Vector2 edgeDir)
    {
        double ts = Vector2Utils.DotProduct(ep, edgeDir);
        if (ts > 0)
        {
            double perpendicularDistance = Vector2Utils.CrossProduct(ep, edgeDir);
            if (Math.Abs(perpendicularDistance) < Math.Abs(distance))
            {
                distance = perpendicularDistance;
                return true;
            }
        }
        return false;
    }

    /// <summary>Restores the upstream fresh-query state without replacing this object.</summary>
    public void Reset()
    {
        // Match a newly constructed selector without allocating a new object.
        _minTrueDistance = new SignedDistance();
        double absDist = Math.Abs(_minTrueDistance.Distance);
        _minNegativePerpendicularDistance = -absDist;
        _minPositivePerpendicularDistance = absDist;
        _nearEdge = null;
        _nearEdgeParam = 0;
    }

    /// <summary>Tests whether the cached edge data is still relevant for the given query point.</summary>
    public bool IsEdgeRelevant(ref EdgeCache cache, EdgeSegment? edge, Vector2 p)
    {
        double delta = EdgeSelectorParams.DISTANCE_DELTA_FACTOR * (p - cache.Point).Length();
        return (
            cache.AbsDistance - delta <= Math.Abs(_minTrueDistance.Distance) ||
            Math.Abs(cache.ADomainDistance) < delta ||
            Math.Abs(cache.BDomainDistance) < delta ||
            IsEndRelevant(cache.ADomainDistance, cache.APerpendicularDistance, delta, true) ||
            IsEndRelevant(cache.BDomainDistance, cache.BPerpendicularDistance, delta, false)
        );
    }

    private bool IsEndRelevant(double domainDist, double perpDist, double delta, bool isStart)
    {
        if (domainDist <= 0) return false;
        if (perpDist < 0)
            return perpDist + delta >= _minNegativePerpendicularDistance;
        else
            return perpDist - delta <= _minPositivePerpendicularDistance;
    }

    /// <summary>Registers a true-distance measurement.</summary>
    public void AddEdgeTrueDistance(EdgeSegment? edge, SignedDistance distance, double param)
    {
        if (distance < _minTrueDistance)
        {
            _minTrueDistance = distance;
            _nearEdge = edge;
            _nearEdgeParam = param;
        }
    }

    /// <summary>Registers a perpendicular-distance measurement.</summary>
    public void AddEdgePerpendicularDistance(double distance)
    {
        if (distance <= 0 && distance > _minNegativePerpendicularDistance)
            _minNegativePerpendicularDistance = distance;
        if (distance >= 0 && distance < _minPositivePerpendicularDistance)
            _minPositivePerpendicularDistance = distance;
    }

    /// <summary>Merges state from another base selector.</summary>
    public void Merge(PerpendicularDistanceSelectorBase other)
    {
        if (other._minTrueDistance < _minTrueDistance)
        {
            _minTrueDistance = other._minTrueDistance;
            _nearEdge = other._nearEdge;
            _nearEdgeParam = other._nearEdgeParam;
        }
        if (other._minNegativePerpendicularDistance > _minNegativePerpendicularDistance)
            _minNegativePerpendicularDistance = other._minNegativePerpendicularDistance;
        if (other._minPositivePerpendicularDistance < _minPositivePerpendicularDistance)
            _minPositivePerpendicularDistance = other._minPositivePerpendicularDistance;
    }

    /// <summary>Computes the final distance value, preferring perpendicular over true.</summary>
    public double ComputeDistance(Vector2 p)
    {
        double minDistance = _minTrueDistance.Distance < 0
            ? _minNegativePerpendicularDistance
            : _minPositivePerpendicularDistance;
        if (_nearEdge != null)
        {
            SignedDistance distance = _minTrueDistance;
            distance = _nearEdge.DistanceToPerpendicularDistance(distance, p, _nearEdgeParam);
            if (Math.Abs(distance.Distance) < Math.Abs(minDistance))
                minDistance = distance.Distance;
        }
        return minDistance;
    }

    /// <summary>Returns the true (not perpendicular) distance of the nearest edge.</summary>
    public SignedDistance TrueDistance() => _minTrueDistance;
}

// --- Perpendicular Distance Selector ---

/// <summary>Selects the nearest edge by its perpendicular distance.</summary>
internal class PerpendicularDistanceSelector : IEdgeSelectorAccessor
{
    private readonly PerpendicularDistanceSelectorBase _base;
    private Vector2 _p;

    public PerpendicularDistanceSelector()
    {
        _base = new PerpendicularDistanceSelectorBase();
    }

    public void Reset(Vector2 p)
    {
        _base.Reset();
        _p = p;
    }

    public void AddEdge(ref EdgeCache cache, EdgeSegment? prevEdge, EdgeSegment? edge, EdgeSegment? nextEdge)
    {
        if (edge == null || prevEdge == null || nextEdge == null) return;
        if (!_base.IsEdgeRelevant(ref cache, edge, _p)) return;

        SignedDistance distance = QuadraticDistance.SignedDistance(edge, _p, out double param);
        _base.AddEdgeTrueDistance(edge, distance, param);
        cache.Point = _p;
        cache.AbsDistance = Math.Abs(distance.Distance);

        Vector2 ap = _p - edge.Point(0);
        Vector2 bp = _p - edge.Point(1);
        Vector2 aDir = edge.Direction(0).Normalize(true);
        Vector2 bDir = edge.Direction(1).Normalize(true);
        Vector2 prevDir = prevEdge.Direction(1).Normalize(true);
        Vector2 nextDir = nextEdge.Direction(0).Normalize(true);
        double add = Vector2Utils.DotProduct(ap, (prevDir + aDir).Normalize(true));
        double bdd = -Vector2Utils.DotProduct(bp, (bDir + nextDir).Normalize(true));

        if (add > 0)
        {
            double pd = distance.Distance;
            if (PerpendicularDistanceSelectorBase.GetPerpendicularDistance(ref pd, ap, -aDir))
                _base.AddEdgePerpendicularDistance(pd = -pd);
            cache.APerpendicularDistance = pd;
        }
        if (bdd > 0)
        {
            double pd = distance.Distance;
            if (PerpendicularDistanceSelectorBase.GetPerpendicularDistance(ref pd, bp, bDir))
                _base.AddEdgePerpendicularDistance(pd);
            cache.BPerpendicularDistance = pd;
        }
        cache.ADomainDistance = add;
        cache.BDomainDistance = bdd;
    }

    public void Merge(object other)
    {
        if (other is PerpendicularDistanceSelector pds)
            _base.Merge(pds._base);
    }

    public double Distance => _base.ComputeDistance(_p);
}

// --- Multi-channel Distance Selector ---

/// <summary>Selects the nearest edge for each of the three color channels by perpendicular distance.</summary>
internal class MultiDistanceSelector : IEdgeSelectorAccessor
{
    private Vector2 _p;
    internal PerpendicularDistanceSelectorBase R { get; } = new();
    internal PerpendicularDistanceSelectorBase G { get; } = new();
    internal PerpendicularDistanceSelectorBase B { get; } = new();

    public void Reset(Vector2 p)
    {
        R.Reset();
        G.Reset();
        B.Reset();
        _p = p;
    }

    public void AddEdge(ref EdgeCache cache, EdgeSegment? prevEdge, EdgeSegment? edge, EdgeSegment? nextEdge)
    {
        if (edge == null || prevEdge == null || nextEdge == null) return;
        if (
            ((edge.Color & EdgeColor.RED) != 0 && R.IsEdgeRelevant(ref cache, edge, _p)) ||
            ((edge.Color & EdgeColor.GREEN) != 0 && G.IsEdgeRelevant(ref cache, edge, _p)) ||
            ((edge.Color & EdgeColor.BLUE) != 0 && B.IsEdgeRelevant(ref cache, edge, _p))
        )
        {
            SignedDistance distance = QuadraticDistance.SignedDistance(edge, _p, out double param);
            if ((edge.Color & EdgeColor.RED) != 0)
                R.AddEdgeTrueDistance(edge, distance, param);
            if ((edge.Color & EdgeColor.GREEN) != 0)
                G.AddEdgeTrueDistance(edge, distance, param);
            if ((edge.Color & EdgeColor.BLUE) != 0)
                B.AddEdgeTrueDistance(edge, distance, param);
            cache.Point = _p;
            cache.AbsDistance = Math.Abs(distance.Distance);

            Vector2 ap = _p - edge.Point(0);
            Vector2 bp = _p - edge.Point(1);
            Vector2 aDir = edge.Direction(0).Normalize(true);
            Vector2 bDir = edge.Direction(1).Normalize(true);
            Vector2 prevDir = prevEdge.Direction(1).Normalize(true);
            Vector2 nextDir = nextEdge.Direction(0).Normalize(true);
            double add = Vector2Utils.DotProduct(ap, (prevDir + aDir).Normalize(true));
            double bdd = -Vector2Utils.DotProduct(bp, (bDir + nextDir).Normalize(true));

            if (add > 0)
            {
                double pd = distance.Distance;
                if (PerpendicularDistanceSelectorBase.GetPerpendicularDistance(ref pd, ap, -aDir))
                {
                    pd = -pd;
                    if ((edge.Color & EdgeColor.RED) != 0) R.AddEdgePerpendicularDistance(pd);
                    if ((edge.Color & EdgeColor.GREEN) != 0) G.AddEdgePerpendicularDistance(pd);
                    if ((edge.Color & EdgeColor.BLUE) != 0) B.AddEdgePerpendicularDistance(pd);
                }
                cache.APerpendicularDistance = pd;
            }
            if (bdd > 0)
            {
                double pd = distance.Distance;
                if (PerpendicularDistanceSelectorBase.GetPerpendicularDistance(ref pd, bp, bDir))
                {
                    if ((edge.Color & EdgeColor.RED) != 0) R.AddEdgePerpendicularDistance(pd);
                    if ((edge.Color & EdgeColor.GREEN) != 0) G.AddEdgePerpendicularDistance(pd);
                    if ((edge.Color & EdgeColor.BLUE) != 0) B.AddEdgePerpendicularDistance(pd);
                }
                cache.BPerpendicularDistance = pd;
            }
            cache.ADomainDistance = add;
            cache.BDomainDistance = bdd;
        }
    }

    public void Merge(object other)
    {
        if (other is MultiDistanceSelector mds)
        {
            R.Merge(mds.R);
            G.Merge(mds.G);
            B.Merge(mds.B);
        }
    }

    public MultiDistance Distance => new MultiDistance(
        R.ComputeDistance(_p),
        G.ComputeDistance(_p),
        B.ComputeDistance(_p));

    /// <summary>Returns the true distance (not perpendicular) of the nearest edge across all channels.</summary>
    public SignedDistance TrueDistance()
    {
        SignedDistance distance = R.TrueDistance();
        if (G.TrueDistance() < distance)
            distance = G.TrueDistance();
        if (B.TrueDistance() < distance)
            distance = B.TrueDistance();
        return distance;
    }
}

// --- Multi + True Distance Selector ---

/// <summary>
/// Selects the nearest edge for each of the three color channels by perpendicular distance
/// and by true distance for the alpha channel.
/// </summary>
internal class MultiAndTrueDistanceSelector : IEdgeSelectorAccessor
{
    private readonly MultiDistanceSelector _multi = new();

    public void Reset(Vector2 p)
    {
        _multi.Reset(p);
    }

    public void AddEdge(ref EdgeCache cache, EdgeSegment? prevEdge, EdgeSegment? edge, EdgeSegment? nextEdge)
    {
        _multi.AddEdge(ref cache, prevEdge, edge, nextEdge);
    }

    public void Merge(object other)
    {
        if (other is MultiAndTrueDistanceSelector mats)
            _multi.Merge(mats._multi);
    }

    public MultiAndTrueDistance Distance
    {
        get
        {
            MultiDistance md = _multi.Distance;
            return new MultiAndTrueDistance(md.R, md.G, md.B, _multi.TrueDistance().Distance);
        }
    }
}
