namespace Lumyte.UI.Charts;

// Immutable range extrema and gap index. Built once by the producer, not on pan.
internal sealed class ChartPointIndex
{
    private readonly IReadOnlyList<ChartPoint> _points;
    private readonly int[] _minimum;
    private readonly int[] _maximum;
    private readonly int[] _gaps;

    internal ChartPointIndex(IReadOnlyList<ChartPoint> points)
    {
        _points = points;
        int count = points.Count;
        _minimum = new int[checked(count * 2)];
        _maximum = new int[checked(count * 2)];
        Array.Fill(_minimum, -1);
        Array.Fill(_maximum, -1);
        var gaps = new List<int>();
        for (int i = 0; i < count; i++)
        {
            if (i > 0 && points[i].X < points[i - 1].X)
            {
                throw new ArgumentException("Virtualized series require nondecreasing X coordinates.", nameof(points));
            }

            if (points[i].Y.HasValue)
            {
                _minimum[count + i] = _maximum[count + i] = i;
            }
            else
            {
                gaps.Add(i);
            }
        }

        for (int i = count - 1; i > 0; i--)
        {
            _minimum[i] = Pick(_minimum[i * 2], _minimum[(i * 2) + 1], minimum: true);
            _maximum[i] = Pick(_maximum[i * 2], _maximum[(i * 2) + 1], minimum: false);
        }

        _gaps = gaps.ToArray();
    }

    internal int Bound(double x, bool upper = false)
    {
        int lo = 0, hi = _points.Count;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) / 2);
            if (_points[mid].X < x || (upper && _points[mid].X == x))
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    internal (int Start, int End) Gaps(int start, int end) => (GapBound(start), GapBound(end));

    internal int Gap(int position) => _gaps[position];

    internal (int Minimum, int Maximum) Extrema(int start, int end)
    {
        int min = -1, max = -1;
        for (int lo = start + _points.Count, hi = end + _points.Count; lo < hi; lo /= 2, hi /= 2)
        {
            if ((lo & 1) != 0)
            {
                min = Pick(min, _minimum[lo], minimum: true);
                max = Pick(max, _maximum[lo++], minimum: false);
            }

            if ((hi & 1) != 0)
            {
                --hi;
                min = Pick(min, _minimum[hi], minimum: true);
                max = Pick(max, _maximum[hi], minimum: false);
            }
        }

        return (min, max);
    }

    private int GapBound(int index)
    {
        int position = Array.BinarySearch(_gaps, index);
        return position >= 0 ? position : ~position;
    }

    private int Pick(int a, int b, bool minimum)
    {
        if (a < 0)
        {
            return b;
        }

        if (b < 0)
        {
            return a;
        }

        double ay = _points[a].Y!.Value, by = _points[b].Y!.Value;
        return ay == by ? Math.Min(a, b) : (minimum ? ay < by : ay > by) ? a : b;
    }
}
