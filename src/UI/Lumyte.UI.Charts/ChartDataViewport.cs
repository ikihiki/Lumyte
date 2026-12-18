using Lumyte.Virtualization;

namespace Lumyte.UI.Charts;

/// <summary>Owns resolution-dependent chart pages using the same bounded cache as virtual scrolling.</summary>
/// <remarks>Use sequentially on the owner thread. Original observations and their immutable index remain owned by the series, outside the page budget.</remarks>
public sealed class ChartDataViewport : IDisposable
{
    private const int BinsPerPage = 64;
    private readonly ChartSeries _series;
    private readonly VirtualCacheOptions _options;
    private VirtualViewport<int, IReadOnlyList<int>>? _cache;
    private Pages? _pages;
    private ChartSeries? _drawing;
    private (int Key, long Revision)[] _drawingPages = [];
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ChartDataViewport"/> class.</summary>
    /// <param name="series">A series constructed with virtualize set to true.</param>
    /// <param name="options">Optional page and CPU bounds.</param>
    public ChartDataViewport(ChartSeries series, VirtualCacheOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (!series.IsVirtualized)
        {
            throw new ArgumentException("An indexed series is required.", nameof(series));
        }

        _series = series;
        _options = options ?? new() { MaxCpuBytes = 32 << 20, MaxEntries = 2048, MaxConcurrentBuilds = 32 };
        if (_options.MaxEntries <= 0 || _options.MaxCpuBytes <= 0 || _options.MaxConcurrentBuilds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options));
        }
    }

    /// <summary>Gets the retained sampled-page bytes, excluding original data and the immutable range index.</summary>
    public long CpuBytes => _cache?.CpuBytes ?? 0;

    /// <summary>Gets the number of page preparations across all levels of detail.</summary>
    public long Builds => _cache?.Builds ?? 0;

    /// <summary>Updates demand from the data range and plot width; Y changes do not invalidate data pages.</summary>
    /// <param name="bounds">The chart's current data bounds.</param>
    /// <param name="pixelWidth">Finite nonnegative logical plot width.</param>
    /// <param name="horizontalPadding">Finite nonnegative horizontal overdraw in logical units, such as half the stroke width.</param>
    public void Update(ChartViewport bounds, float pixelWidth, float horizontalPadding = 0)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(bounds);
        if (!float.IsFinite(pixelWidth) || pixelWidth < 0 || !float.IsFinite(horizontalPadding) || horizontalPadding < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pixelWidth));
        }

        ChartPointIndex index = _series.Index!;
        int count = _series.Points.Count;
        double padding = pixelWidth > 0 ? horizontalPadding / (double)pixelWidth * (bounds.MaximumX - bounds.MinimumX) : 0;
        int start = Math.Max(0, index.Bound(bounds.MinimumX - padding) - 1);
        int end = Math.Min(count, index.Bound(bounds.MaximumX + padding, upper: true) + 1);
        int target = (int)Math.Clamp(Math.Ceiling((double)pixelWidth) * 2, 1, 1 << 20);
        int stride = 1;
        while ((long)stride * target < end - start && stride <= int.MaxValue / 2 / BinsPerPage)
        {
            stride *= 2;
        }

        if (_cache is null)
        {
            _pages = new(_series);
            _cache = new(_pages, _pages, _options);
        }

        _pages!.SetStride(stride);
        double extent = (double)stride * BinsPerPage;
        VirtualBounds visible = new(start, 0, pixelWidth == 0 ? 0 : Math.Max(0, end - start), 1);
        _cache.Update(VirtualScrollRanges.ForList(extent, extent * 2, VirtualAxis.Horizontal).CreateView(visible));
    }

    /// <summary>Advances shared-cache queries and bounded synchronous page preparations without waiting on I/O.</summary>
    /// <param name="budget">The cooperative owner CPU budget.</param>
    /// <param name="cancellationToken">Cancels this advancement.</param>
    /// <returns>Whether cache work progressed.</returns>
    public bool Advance(TimeSpan budget, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _cache?.Advance(budget, cancellationToken) ?? false;
    }

    /// <summary>Pins visible pages with original point indices, readiness and budget-limit states.</summary>
    /// <returns>A snapshot which the caller must dispose.</returns>
    public VirtualVisibleSnapshot<int, IReadOnlyList<int>> AcquireVisible()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return (_cache ?? throw new InvalidOperationException("Call Update first.")).AcquireVisible();
    }

    /// <summary>Copies ready visible pages into a drawing series; never silently returns incomplete data.</summary>
    /// <returns>A non-indexed drawing series. Inspection should continue to use the original series.</returns>
    public ChartSeries CreateSeries()
    {
        using VirtualVisibleSnapshot<int, IReadOnlyList<int>> snapshot = AcquireVisible();
        if (!snapshot.IsComplete)
        {
            throw new InvalidOperationException("Chart data is not ready; inspect the visible snapshot for pending or budget-limited pages.");
        }

        (int Key, long Revision)[] pages = snapshot.Items.Select(page => (page.Item.Key, page.Item.Revision)).ToArray();
        if (_drawing is not null && _drawingPages.SequenceEqual(pages))
        {
            return _drawing;
        }

        var points = new List<ChartPoint>();
        int previous = -1;
        foreach (VirtualVisibleItem<int, IReadOnlyList<int>> page in snapshot.Items)
        {
            foreach (int index in page.Value!)
            {
                if (index > previous)
                {
                    points.Add(_series.Points[index]);
                    previous = index;
                }
            }
        }

        _drawingPages = pages;
        return _drawing = new(_series.Key, _series.Name, points, _series.Color);
    }

    /// <summary>Releases sampled pages; the series and its immutable index are not disposed.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _cache?.Dispose();
            _drawing = null;
            _drawingPages = [];
        }
    }

    private sealed class Pages(ChartSeries series) : IVirtualLayout<int>, IVirtualContentSource<int, IReadOnlyList<int>>
    {
        private VirtualListLayout<int>? _layout;
        private int _stride;

        public long Generation { get; private set; }

        public VirtualQueryPage<int> Query(VirtualBounds bounds, int maximumItems, object? continuation) =>
            _layout!.Query(bounds, maximumItems, continuation);

        public long EstimateCpuBytes(VirtualItem<int> item) => 256L + ((long)Capacity(item.Key, (int)item.Revision) * sizeof(int) * 2);

        public ValueTask<VirtualContent<IReadOnlyList<int>>> PrepareAsync(VirtualItem<int> item, VirtualBuildContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            context.EnsureReservation(EstimateCpuBytes(item));
            int stride = (int)item.Revision;
            (int start, int end) = Range(item.Key, stride);
            var selected = new List<int>(Capacity(item.Key, stride));
            for (int first = start; first < end;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int last = (int)Math.Min(end, (long)first + stride);
                (int Minimum, int Maximum) extrema = series.Index!.Extrema(first, last);
                selected.Add(first);
                if (extrema.Minimum >= 0)
                {
                    selected.Add(extrema.Minimum);
                }

                if (extrema.Maximum >= 0)
                {
                    selected.Add(extrema.Maximum);
                }

                selected.Add(last - 1);
                (int Start, int End) gaps = series.Index.Gaps(first, last);
                for (int gap = gaps.Start; gap < gaps.End; gap++)
                {
                    int at = series.Index.Gap(gap);
                    if (at > first)
                    {
                        selected.Add(at - 1);
                    }

                    selected.Add(at);
                    if (at + 1 < last)
                    {
                        selected.Add(at + 1);
                    }
                }

                first = last;
            }

            selected.Sort();
            int unique = 0;
            for (int i = 0; i < selected.Count; i++)
            {
                if (unique == 0 || selected[i] != selected[unique - 1])
                {
                    selected[unique++] = selected[i];
                }
            }

            int[] result = new int[unique];
            selected.CopyTo(0, result, 0, unique);
            IReadOnlyList<int> value = Array.AsReadOnly(result);
            return ValueTask.FromResult(new VirtualContent<IReadOnlyList<int>>(value, 64L + ((long)result.Length * sizeof(int))));
        }

        internal void SetStride(int stride)
        {
            if (_stride != stride)
            {
                int extent = checked(stride * BinsPerPage);
                _layout = new((int)(((long)series.Points.Count + extent - 1) / extent), extent, 1, i => i, VirtualAxis.Horizontal, _ => stride);
                _stride = stride;
                Generation++;
            }
        }

        private (int Start, int End) Range(int key, int stride)
        {
            long extent = (long)stride * BinsPerPage;
            return ((int)Math.Max(0, ((long)key * extent) - 1), (int)Math.Min(series.Points.Count, (((long)key + 1) * extent) + 1));
        }

        private int Capacity(int key, int stride)
        {
            (int start, int end) = Range(key, stride);
            (int Start, int End) gaps = series.Index!.Gaps(start, end);
            return checked(((BinsPerPage + 2) * 4) + ((gaps.End - gaps.Start) * 3));
        }
    }
}
