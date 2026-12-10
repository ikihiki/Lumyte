using System.Diagnostics;

namespace Lumyte.Virtualization;

/// <summary>Owns bounded immutable content for visible and nearby layout items.</summary>
/// <remarks>Call owner operations sequentially. Sources must promptly yield; background work must cooperate with cancellation.</remarks>
/// <typeparam name="TKey">The stable key type.</typeparam>
/// <typeparam name="TValue">The immutable content type.</typeparam>
public sealed class VirtualViewport<TKey, TValue> : IDisposable, IAsyncDisposable
    where TKey : notnull
{
    private readonly object _gate = new();
    private readonly IVirtualLayout<TKey> _layout;
    private readonly IVirtualContentSource<TKey, TValue> _source;
    private readonly VirtualCacheOptions _options;
    private readonly IVirtualContentAccounting<TValue>? _accounting;
    private readonly Dictionary<TKey, Entry> _entries = [];
    private readonly HashSet<Entry> _owned = [];
    private VirtualView? _view;
    private object? _continuation;
    private long _generation = long.MinValue;
    private long _sequence;
    private long _residentBytes;
    private long _reservedBytes;
    private int _phase;
    private bool _queryLimited;
    private bool _disposed;
    private bool _advancing;
    private bool _notifying;

    /// <summary>Initializes a new instance of the <see cref="VirtualViewport{TKey, TValue}"/> class.</summary>
    /// <param name="layout">The borrowed owner-thread layout.</param>
    /// <param name="source">The borrowed asynchronous content source.</param>
    /// <param name="options">Positive admission limits.</param>
    /// <param name="accounting">An optional exclusively owned, initially empty shared-owner ledger.</param>
    public VirtualViewport(IVirtualLayout<TKey> layout, IVirtualContentSource<TKey, TValue> source, VirtualCacheOptions options, IVirtualContentAccounting<TValue>? accounting = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        if (options.MaxCpuBytes <= 0 || options.MaxEntries <= 0 || options.MaxConcurrentBuilds <= 0 || accounting is { CpuBytes: not 0 })
        {
            throw new ArgumentOutOfRangeException(nameof(options));
        }

        (_layout, _source, _options) = (layout, source, options);
        _accounting = accounting;
    }

    /// <summary>Occurs on the owner after adoption or a changed availability state.</summary>
    public event Action? Changed;

    /// <summary>Gets retained and pinned CPU bytes, including retired content.</summary>
    public long CpuBytes
    {
        get
        {
            lock (_gate)
            {
                return _residentBytes;
            }
        }
    }

    /// <summary>Gets peak CPU reservations, including cancelled work awaiting completion.</summary>
    public long ReservedBytes
    {
        get
        {
            lock (_gate)
            {
                return _reservedBytes;
            }
        }
    }

    /// <summary>Gets the number of actual unfinished or uncollected builds.</summary>
    public int ActiveBuilds
    {
        get
        {
            lock (_gate)
            {
                return _owned.Count(entry => entry.Operation is not null);
            }
        }
    }

    /// <summary>Gets the number of reusable ready entries.</summary>
    public int ReadyCount
    {
        get
        {
            lock (_gate)
            {
                return _entries.Values.Count(entry => entry.Content is not null);
            }
        }
    }

    /// <summary>Gets the cumulative number of started builds.</summary>
    public long Builds { get; private set; }

    /// <summary>Gets the cumulative number of successful ready lookups.</summary>
    public long CacheHits { get; private set; }

    /// <summary>Gets the cumulative number of completed content publications.</summary>
    public long Publications { get; private set; }

    /// <summary>Gets the cumulative number of cache retirements.</summary>
    public long Evictions { get; private set; }

    /// <summary>Counts current entries in an availability state.</summary>
    /// <param name="state">The state to count.</param>
    /// <param name="visibleOnly">Whether to count visible placements only.</param>
    /// <returns>The matching count.</returns>
    public int Count(VirtualItemState state, bool visibleOnly = false)
    {
        lock (_gate)
        {
            return _entries.Values.Count(entry => entry.State == state && (!visibleOnly || entry.Visible));
        }
    }

    /// <summary>Updates demand without rebuilding content for changed placement alone.</summary>
    /// <param name="view">Finite nested regions.</param>
    public void Update(VirtualView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (!view.Visible.IsValid || !view.Preload.IsValid || !view.Retention.IsValid
            || !view.Preload.Contains(view.Visible) || !view.Retention.Contains(view.Preload))
        {
            throw new ArgumentException("Viewport regions must be finite and nested.", nameof(view));
        }

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_view != view || _generation != _layout.Generation)
            {
                _view = view;
                RestartQuery();
            }
        }
    }

    /// <summary>Processes bounded query pages and publications and starts asynchronous work without waiting for it.</summary>
    /// <param name="budget">A nonnegative cooperative owner CPU time budget.</param>
    /// <param name="cancellationToken">Cancels this advancement, preserving shared work.</param>
    /// <returns>A synchronously completed operation; source work continues independently.</returns>
    public ValueTask AdvanceAsync(TimeSpan budget, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(budget, TimeSpan.Zero);
        cancellationToken.ThrowIfCancellationRequested();
        bool changed = false;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_advancing || _notifying)
            {
                throw new InvalidOperationException("Viewport advancement cannot be reentered.");
            }

            _advancing = true;
            try
            {
                long started = Stopwatch.GetTimestamp();
                if (_view is not null && _generation != _layout.Generation)
                {
                    RestartQuery();
                }

                foreach (Entry entry in _owned.Where(entry => entry.Operation is { IsCompleted: true }).ToArray())
                {
                    if (budget == TimeSpan.Zero || Stopwatch.GetElapsedTime(started) >= budget)
                    {
                        break;
                    }

                    changed |= Collect(entry);
                }

                while (_view is not null && _phase < 2 && !_queryLimited && Stopwatch.GetElapsedTime(started) < budget)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    QueryPage();
                    changed = true;
                }

                if (_phase == 2)
                {
                    foreach (Entry entry in _entries.Values)
                    {
                        if (entry.Priority >= 2 && entry.Operation is not null)
                        {
                            entry.Cancellation?.Cancel();
                        }
                    }
                }

                int active = _owned.Count(entry => entry.Operation is not null);
                foreach (Entry entry in _entries.Values.Where(entry => entry.Priority < 2 && entry.Operation is null
                    && entry.Content is null && entry.State != VirtualItemState.Failed).OrderBy(entry => entry.Priority).ThenBy(entry => entry.Sequence).ToArray())
                {
                    if (active >= _options.MaxConcurrentBuilds || Stopwatch.GetElapsedTime(started) >= budget)
                    {
                        break;
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    if (!entry.Retired && entry.Priority < 2 && entry.Operation is null && entry.Content is null && entry.State != VirtualItemState.Failed)
                    {
                        changed |= Start(entry);
                        active = _owned.Count(value => value.Operation is not null);
                    }
                }
            }
            finally
            {
                _advancing = false;
            }
        }

        if (changed)
        {
            _notifying = true;
            try
            {
                Changed?.Invoke();
            }
            finally
            {
                _notifying = false;
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Looks up reusable content, valid until the next owner mutation unless pinned by a snapshot.</summary>
    /// <param name="key">The stable content key.</param>
    /// <param name="value">The ready value.</param>
    /// <returns>Whether content is ready.</returns>
    public bool TryGetReady(TKey key, out TValue? value)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_entries.TryGetValue(key, out Entry? entry) && entry.Content is { } content)
            {
                entry.LastUse = ++_sequence;
                value = content.Value;
                CacheHits++;
                return true;
            }

            value = default;
            return false;
        }
    }

    /// <summary>Gets availability without changing retention order.</summary>
    /// <param name="key">The stable key.</param>
    /// <returns>The state, or null if the query has not discovered the key.</returns>
    public VirtualItemState? GetState(TKey key)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(key, out Entry? entry) ? entry.State : null;
        }
    }

    /// <summary>Acquires a pinned visible snapshot, including unresolved query regions.</summary>
    /// <returns>The owned snapshot.</returns>
    public VirtualVisibleSnapshot<TKey, TValue> AcquireVisible()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            Entry[] entries = _entries.Values.Where(entry => entry.Visible).OrderBy(entry => entry.Item.Order).ThenBy(entry => entry.Sequence).ToArray();
            foreach (Entry entry in entries)
            {
                entry.Pins++;
            }

            VirtualVisibleItem<TKey, TValue>[] items = entries.Select(entry => new VirtualVisibleItem<TKey, TValue>(entry.Item, entry.State, entry.Content is { } content ? content.Value : default, entry.Error)).ToArray();
            VirtualBounds[] unresolved = _view is not null && (_phase == 0 || _queryLimited) ? [_view.Visible] : [];
            return new(items, unresolved, () => Release(entries));
        }
    }

    /// <summary>Retries a failed key; revision changes retry automatically.</summary>
    /// <param name="key">The stable key.</param>
    public void Retry(TKey key)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_entries.TryGetValue(key, out Entry? entry) && entry.State == VirtualItemState.Failed)
            {
                entry.State = VirtualItemState.Pending;
                entry.Error = null;
                entry.Estimate = null;
            }
        }
    }

    /// <summary>Invalidates a key, preserving outstanding snapshot and build ownership.</summary>
    /// <param name="key">The obsolete key.</param>
    public void Remove(TKey key)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out Entry? entry))
            {
                Retire(entry);
            }
        }
    }

    /// <summary>Stops work and releases unpinned content, reclaiming late results on completion.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (Entry entry in _entries.Values.ToArray())
            {
                Retire(entry);
            }

            foreach (Entry entry in _owned.ToArray())
            {
                if (entry.Operation is { } operation)
                {
                    _ = operation.ContinueWith(
                        _ =>
                        {
                            lock (_gate)
                            {
                                Collect(entry);
                            }
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                }
            }

            Changed = null;
        }
    }

    /// <summary>Cancels and drains all asynchronous producers; outstanding snapshots remain valid.</summary>
    /// <returns>The producer cleanup completion.</returns>
    public async ValueTask DisposeAsync()
    {
        Task[] operations;
        lock (_gate)
        {
            operations = _owned.Where(entry => entry.Operation is not null).Select(entry => (Task)entry.Operation!).ToArray();
            Dispose();
        }

        try
        {
            await Task.WhenAll(operations).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Each result and failure is reclaimed by the disposal continuation.
        }

        lock (_gate)
        {
            foreach (Entry entry in _owned.ToArray())
            {
                Collect(entry);
            }
        }
    }

    private void RestartQuery()
    {
        _generation = _layout.Generation;
        _continuation = null;
        _phase = 0;
        _queryLimited = false;
        foreach (Entry entry in _entries.Values)
        {
            entry.Visible = false;
            entry.Priority = _view!.Retention.Intersects(entry.Item.Bounds) ? 2 : 3;
        }
    }

    private void QueryPage()
    {
        VirtualBounds bounds = _phase == 0 ? _view!.Visible : _view!.Preload;
        int limit = Math.Min(64, _options.MaxEntries);
        VirtualQueryPage<TKey> page = _layout.Query(bounds, limit, _continuation);
        if (page.Items.Count > limit || (page.Items.Count == 0 && page.Continuation is not null))
        {
            throw new InvalidOperationException("Layout must return bounded, progressing pages.");
        }

        foreach (VirtualItem<TKey> item in page.Items)
        {
            if (!item.Bounds.IsValid || item.Key is null)
            {
                throw new InvalidOperationException("Layout returned invalid bounds or a null key.");
            }

            if (!item.Bounds.Intersects(bounds))
            {
                continue;
            }

            if (_entries.TryGetValue(item.Key, out Entry? old) && old.Item.Revision != item.Revision)
            {
                Retire(old);
            }

            if (!_entries.TryGetValue(item.Key, out Entry? entry))
            {
                while (_owned.Count >= _options.MaxEntries && Evict(null))
                {
                }

                if (_owned.Count >= _options.MaxEntries)
                {
                    _queryLimited = true;
                    return;
                }

                entry = new(item, ++_sequence);
                _entries.Add(item.Key, entry);
                _owned.Add(entry);
            }

            entry.Item = item;
            entry.Visible |= item.Bounds.Intersects(_view!.Visible);
            entry.Priority = entry.Visible ? 0 : 1;
        }

        _continuation = page.Continuation;
        if (_continuation is null)
        {
            _phase++;
        }
    }

    private bool Start(Entry entry)
    {
        long reservation;
        try
        {
            reservation = entry.Estimate ??= _source.EstimateCpuBytes(entry.Item);
            if (reservation <= 0)
            {
                throw new InvalidOperationException("A source must reserve positive peak CPU bytes.");
            }
        }
        catch (Exception error)
        {
            entry.Error = error;
            entry.State = VirtualItemState.Failed;
            return true;
        }

        // Keep one execution slot and half the byte budget available for new visible work.
        int active = _owned.Count(value => value.Operation is not null);
        long available = _options.MaxCpuBytes - _residentBytes - _reservedBytes;
        if (entry.Priority != 0 && (active >= Math.Max(1, _options.MaxConcurrentBuilds - 1) || reservation > available / 2))
        {
            return false;
        }

        if (entry.Priority != 0 && _entries.Values.Any(value => value.Visible && value.State is VirtualItemState.Pending or VirtualItemState.BudgetLimited))
        {
            return false;
        }

        while (reservation > available && Evict(entry))
        {
            available = _options.MaxCpuBytes - _residentBytes - _reservedBytes;
        }

        if (reservation > available)
        {
            bool changed = entry.State != VirtualItemState.BudgetLimited;
            entry.State = VirtualItemState.BudgetLimited;
            return changed;
        }

        entry.Reservation = reservation;
        _reservedBytes += reservation;
        entry.Cancellation = new();
        var context = new VirtualBuildContext(reservation, bytes => ReserveAdditional(entry, bytes));
        entry.State = VirtualItemState.Pending;
        try
        {
            entry.Operation = _source.PrepareAsync(entry.Item, context, entry.Cancellation.Token).AsTask();
        }
        catch (Exception error)
        {
            entry.Operation = Task.FromException<VirtualContent<TValue>>(error);
        }

        Builds++;
        return true;
    }

    private bool ReserveAdditional(Entry entry, long bytes)
    {
        lock (_gate)
        {
            if (_disposed || entry.Retired || bytes > _options.MaxCpuBytes - _residentBytes - _reservedBytes)
            {
                return false;
            }

            entry.Reservation += bytes;
            _reservedBytes += bytes;
            return true;
        }
    }

    private bool Collect(Entry entry)
    {
        if (entry.Operation is not { IsCompleted: true } operation)
        {
            return false;
        }

        entry.Operation = null;
        _reservedBytes -= entry.Reservation;
        try
        {
            VirtualContent<TValue> result = operation.GetAwaiter().GetResult();
            if (entry.Retired || _disposed)
            {
                result.Dispose();
            }
            else if (result.CpuBytes < 0 || result.CpuBytes > entry.Reservation)
            {
                result.Dispose();
                entry.State = VirtualItemState.Failed;
                entry.Error = new InvalidOperationException("Source result exceeded its CPU reservation.");
            }
            else
            {
                if (_accounting is null)
                {
                    _residentBytes += result.CpuBytes;
                }
                else
                {
                    try
                    {
                        _accounting.Add(result.Value);
                        long bytes = _accounting.CpuBytes;
                        if (bytes < _residentBytes || bytes - _residentBytes > result.CpuBytes)
                        {
                            _accounting.Remove(result.Value);
                            throw new InvalidOperationException("Shared-owner accounting exceeded the result's declared CPU charge.");
                        }

                        _residentBytes = bytes;
                    }
                    catch
                    {
                        result.Dispose();
                        throw;
                    }
                }

                entry.Content = result;
                entry.State = VirtualItemState.Ready;
                entry.LastUse = ++_sequence;
                Publications++;
            }
        }
        catch (OperationCanceledException) when (entry.Cancellation!.IsCancellationRequested)
        {
            entry.State = VirtualItemState.Pending;
        }
        catch (Exception error)
        {
            entry.Error = error;
            entry.State = VirtualItemState.Failed;
        }
        finally
        {
            entry.Reservation = 0;
            entry.Cancellation?.Dispose();
            entry.Cancellation = null;
            Cleanup(entry);
        }

        return true;
    }

    private bool Evict(Entry? requester)
    {
        Entry? candidate = _entries.Values.Where(entry => !ReferenceEquals(entry, requester) && entry.Pins == 0
            && entry.Operation is null && !entry.Visible && (requester is null || entry.Content is not null)
            && (requester?.Priority == 0 || _phase == 0 || entry.Priority >= 2))
            .OrderByDescending(entry => entry.Priority).ThenBy(entry => entry.LastUse).FirstOrDefault();
        if (candidate is null)
        {
            return false;
        }

        Retire(candidate);
        return true;
    }

    private void Retire(Entry entry)
    {
        _entries.Remove(entry.Item.Key);
        entry.Retired = true;
        entry.Cancellation?.Cancel();
        Evictions++;
        Cleanup(entry);
    }

    private void Release(Entry[] entries)
    {
        lock (_gate)
        {
            foreach (Entry entry in entries)
            {
                entry.Pins--;
                Cleanup(entry);
            }

            if (!_disposed && _queryLimited)
            {
                RestartQuery();
            }
        }
    }

    private void Cleanup(Entry entry)
    {
        if (!entry.Retired || entry.Pins != 0 || entry.Operation is not null)
        {
            return;
        }

        if (entry.Content is { } content)
        {
            if (_accounting is null)
            {
                _residentBytes -= content.CpuBytes;
            }
            else
            {
                _accounting.Remove(content.Value);
                _residentBytes = _accounting.CpuBytes;
            }

            entry.Content = null;
            content.Dispose();
        }

        _owned.Remove(entry);
    }

    private sealed class Entry(VirtualItem<TKey> item, long sequence)
    {
        internal VirtualItem<TKey> Item { get; set; } = item;

        internal long Sequence { get; } = sequence;

        internal int Priority { get; set; }

        internal bool Visible { get; set; }

        internal bool Retired { get; set; }

        internal int Pins { get; set; }

        internal long LastUse { get; set; }

        internal long Reservation { get; set; }

        internal long? Estimate { get; set; }

        internal VirtualItemState State { get; set; }

        internal Exception? Error { get; set; }

        internal CancellationTokenSource? Cancellation { get; set; }

        internal Task<VirtualContent<TValue>>? Operation { get; set; }

        internal VirtualContent<TValue>? Content { get; set; }
    }
}
