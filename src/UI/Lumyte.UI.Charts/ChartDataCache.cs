using Lumyte.Virtualization;

namespace Lumyte.UI.Charts;

// Per mounted plot: series data/index are immutable; page caches never cross consumers.
internal sealed class ChartDataCache : IDisposable
{
    private readonly Dictionary<ChartSeries, ChartDataViewport> _windows = [];
    private ChartSeries[] _source = [];
    private IReadOnlyList<ChartSeries> _prepared = Array.Empty<ChartSeries>();
    private ChartViewport? _bounds;
    private float _width;
    private float _padding;

    public void Dispose()
    {
        foreach (ChartDataViewport window in _windows.Values)
        {
            window.Dispose();
        }

        _windows.Clear();
        _source = [];
        _prepared = Array.Empty<ChartSeries>();
        _bounds = null;
    }

    internal IReadOnlyList<ChartSeries> Resolve(IReadOnlyList<ChartSeries> source, ChartViewport bounds, float width, float padding)
    {
        if (_bounds == bounds && _width == width && _padding == padding && _source.SequenceEqual(source))
        {
            return _prepared;
        }

        foreach (ChartSeries removed in _windows.Keys.Where(item => !source.Contains(item)).ToArray())
        {
            _windows[removed].Dispose();
            _windows.Remove(removed);
        }

        var prepared = new ChartSeries[source.Count];
        for (int i = 0; i < source.Count; i++)
        {
            ChartSeries series = source[i];
            if (!series.IsVirtualized)
            {
                prepared[i] = series;
                continue;
            }

            if (!_windows.TryGetValue(series, out ChartDataViewport? window))
            {
                _windows.Add(series, window = new(series));
            }

            window.Update(bounds, width, padding);

            // Producers query immutable extrema rather than scanning all observations.
            // Never publish a partial line as though it were complete.
            for (int step = 0; ; step++)
            {
                using VirtualVisibleSnapshot<int, IReadOnlyList<int>> snapshot = window.AcquireVisible();
                if (snapshot.IsComplete)
                {
                    break;
                }

                if (step >= 4098 || !window.Advance(TimeSpan.FromMilliseconds(10)))
                {
                    throw new InvalidOperationException("Chart data exceeds the automatic page cache; use ChartDataViewport to handle readiness and custom budgets explicitly.");
                }
            }

            prepared[i] = window.CreateSeries();
        }

        _source = source.ToArray();
        _bounds = bounds;
        _width = width;
        _padding = padding;
        return _prepared = prepared;
    }
}
