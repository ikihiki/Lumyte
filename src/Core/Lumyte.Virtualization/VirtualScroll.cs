using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Lumyte.Virtualization;

/// <summary>Coordinates per-item command preparation and a ring of completed drawing results.</summary>
/// <remarks>
/// Use on a serialized owner. Submit only local requests, in preferred preparation order.
/// Visible work precedes preload. The renderer must yield promptly and finish all GPU writes
/// before returning. Finish frame reads before the next advancement or disposal.
/// </remarks>
/// <typeparam name="TKey">Stable item identity.</typeparam>
/// <typeparam name="TCommands">Immutable drawing commands owned by the CPU viewport.</typeparam>
/// <typeparam name="TResult">A completed image or other independently owned result.</typeparam>
public sealed class VirtualScroll<TKey, TCommands, TResult> : IAsyncDisposable
    where TKey : notnull
    where TResult : class, IDisposable
{
    private readonly Requests _requests = new();
    private readonly VirtualViewport<TKey, TCommands> _commands;
    private readonly VirtualResultRing<(TKey Key, long Revision), TResult> _ring;
    private readonly Func<VirtualItem<TKey>, TCommands, CancellationToken, ValueTask<(TResult Result, long Bytes)>> _render;
    private readonly int _limit;
    private readonly Dictionary<TKey, (long Revision, Exception Error)> _errors = [];
    private readonly HashSet<TKey> _limited = [];
    private readonly List<VirtualScrollItem<TKey>> _pending = [];
    private readonly Dictionary<TKey, int> _positions = [];
    private readonly HashSet<(long Column, long Row)> _addresses = [];
    private readonly Comparison<VirtualScrollItem<TKey>> _paintOrder;
    private List<VirtualScrollItem<TKey>> _demand = [];
    private List<VirtualScrollItem<TKey>> _nextDemand = [];
    private VirtualView? _view;
    private Work? _work;
    private Task? _stop;

    /// <summary>Initializes a new instance of the <see cref="VirtualScroll{TKey,TCommands,TResult}"/> class.</summary>
    /// <param name="source">Command producer. Acquire source leases on invocation and release them after preparation.</param>
    /// <param name="options">CPU content, build and request limits.</param>
    /// <param name="columns">Horizontal ring period. Use one for a vertical list.</param>
    /// <param name="rows">Vertical ring period. Use one for a horizontal list.</param>
    /// <param name="maxResultBytes">Maximum number of retained image bytes, excluding the single in-flight result.</param>
    /// <param name="render">Serialized asynchronous renderer. Transfers a completed result and its byte charge.</param>
    /// <param name="accounting">Optional shared command storage ledger.</param>
    public VirtualScroll(
        IVirtualContentSource<TKey, TCommands> source,
        VirtualCacheOptions options,
        int columns,
        int rows,
        long maxResultBytes,
        Func<VirtualItem<TKey>, TCommands, CancellationToken, ValueTask<(TResult Result, long Bytes)>> render,
        IVirtualContentAccounting<TCommands>? accounting = null)
    {
        ArgumentNullException.ThrowIfNull(render);
        _commands = new(_requests, source, options, accounting);
        _ring = new(columns, rows, maxResultBytes);
        _limit = options.MaxEntries;
        _render = render;
        _paintOrder = ComparePaintOrder;
    }

    /// <summary>Gets the retained command charge, including pinned commands.</summary>
    public long CommandBytes => _commands.CpuBytes;

    /// <summary>Gets CPU reservations for unfinished command builds.</summary>
    public long ReservedBytes => _commands.ReservedBytes;

    /// <summary>Gets the number of started command preparations.</summary>
    public long CommandBuilds => _commands.Builds;

    /// <summary>Gets the number of active command preparations.</summary>
    public int ActiveBuilds => _commands.ActiveBuilds;

    /// <summary>Gets the number of actual result renders started, including retries.</summary>
    public long Renders { get; private set; }

    /// <summary>Gets the number of renders started for items already visible at admission.</summary>
    public long VisibleRenders { get; private set; }

    /// <summary>Gets the retained charge for completed results.</summary>
    public long ResultBytes => _ring.RetainedBytes;

    /// <summary>Gets the occupied result slot count.</summary>
    public int ResultCount => _ring.Count;

    /// <summary>Gets a value indicating whether the renderer is producing a result.</summary>
    public bool IsRendering => _work is not null;

    /// <summary>Gets the number of outstanding image requests, including failures awaiting a retry.</summary>
    public int OutstandingCount => _pending.Count;

    /// <summary>Gets the current visible requests in painter order, including unfinished items.</summary>
    public IReadOnlyList<VirtualScrollItem<TKey>> Visible { get; private set; } = [];

    /// <summary>Requests a bounded window from a list, grid or custom layout.</summary>
    /// <param name="view">Visible, preparation and retention bounds.</param>
    /// <param name="layout">Owner-thread layout index.</param>
    /// <param name="address">Absolute ring address for each item.</param>
    public void Update(VirtualView view, IVirtualLayout<TKey> layout, Func<VirtualItem<TKey>, (long Column, long Row)> address)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(address);
        var requests = new List<VirtualScrollItem<TKey>>();
        object? cursor = null;
        do
        {
            int limit = Math.Min(64, _limit - requests.Count);
            if (limit == 0)
            {
                throw new InvalidOperationException("The preparation window exceeds MaxEntries.");
            }

            VirtualQueryPage<TKey> page = layout.Query(view.Preload, limit, cursor);
            if (page.Items.Count > limit || (page.Items.Count == 0 && page.Continuation is not null))
            {
                throw new InvalidOperationException("Layout must supply bounded, progressing pages.");
            }

            foreach (VirtualItem<TKey> item in page.Items)
            {
                (long column, long row) = address(item);
                requests.Add(new(item, column, row));
            }

            cursor = page.Continuation;
        }
        while (cursor is not null);

        Update(view, requests);
    }

    /// <summary>Replaces demand with explicit per-item requests, for example when online items arrive independently.</summary>
    /// <param name="view">Nested content regions. Only requests intersecting preload are eligible.</param>
    /// <param name="requests">Current bounded window. Use unique keys and absolute addresses. Include all rendering dependencies in the key or revision.</param>
    public void Update(VirtualView view, IReadOnlyList<VirtualScrollItem<TKey>> requests)
    {
        ObjectDisposedException.ThrowIf(_stop is not null, this);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(requests);
        if (requests.Count > _limit || !view.Visible.IsValid || !view.Preload.IsValid || !view.Retention.IsValid
            || !view.Preload.Contains(view.Visible) || !view.Retention.Contains(view.Preload))
        {
            throw new ArgumentException("The view must have nested finite bounds and at most MaxEntries requests.");
        }

        // Work in a separate buffer until validation succeeds. A rejected update must leave
        // the current demand, the visible snapshot and any in-flight renderer intact.
        try
        {
            int visibleCount = CollectRequests(view, requests);
            ReadOnlySpan<VirtualScrollItem<TKey>> next = CollectionsMarshal.AsSpan(_nextDemand);
            ReadOnlySpan<VirtualScrollItem<TKey>> current = CollectionsMarshal.AsSpan(_demand);
            if (_view == view && next.SequenceEqual(current))
            {
                return;
            }

            if (visibleCount != Visible.Count || !next[..visibleCount].SequenceEqual(current[..visibleCount]))
            {
                Visible = PublishVisible(next[..visibleCount]);
            }

            foreach ((TKey key, (long Revision, Exception Error) failure) in _errors)
            {
                if (!_positions.TryGetValue(key, out int index) || requests[index].Item.Revision != failure.Revision
                    || !requests[index].Item.Bounds.Intersects(view.Preload))
                {
                    _errors.Remove(key);
                }
            }

            if (_work is { } active && (!_positions.TryGetValue(active.Request.Item.Key, out int position)
                || !Matches(requests[position], active.Request) || !requests[position].Item.Bounds.Intersects(view.Preload)))
            {
                active.Stop.Cancel();
            }

            _view = view;
            (_demand, _nextDemand) = (_nextDemand, _demand);
            _limited.Clear();
            _pending.Clear();
            foreach (VirtualScrollItem<TKey> request in _demand)
            {
                if (!ContainsResult(request))
                {
                    _pending.Add(request);
                }
            }

            RefreshRequests();
            _commands.Update(view);
        }
        finally
        {
            _nextDemand.Clear();
            _positions.Clear();
            _addresses.Clear();
        }
    }

    /// <summary>Collects completed results and starts work without waiting for a producer or GPU.</summary>
    /// <param name="budget">Cooperative budget for CPU viewport work.</param>
    /// <param name="cancellationToken">Cancels this pump only.</param>
    /// <returns>A synchronously completed operation.</returns>
    public ValueTask AdvanceAsync(TimeSpan budget, CancellationToken cancellationToken = default)
    {
        Advance(budget, cancellationToken);
        return ValueTask.CompletedTask;
    }

    /// <summary>Collects completed results and starts eligible work without waiting for a producer.</summary>
    /// <param name="budget">Cooperative budget for CPU viewport work.</param>
    /// <param name="cancellationToken">Cancels this pump only.</param>
    /// <returns>Whether the viewport progressed or a result producer started or finished.</returns>
    public bool Advance(TimeSpan budget, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_stop is not null, this);
        ArgumentOutOfRangeException.ThrowIfLessThan(budget, TimeSpan.Zero);
        cancellationToken.ThrowIfCancellationRequested();
        if (budget == TimeSpan.Zero)
        {
            return false;
        }

        bool changed = false;
        if (_work is { Operation.IsCompleted: true } work)
        {
            Complete(work);
            changed = true;
        }

        changed |= _commands.Advance(budget, cancellationToken);
        if (_work is null)
        {
            foreach (VirtualScrollItem<TKey> request in _pending)
            {
                if (_errors.ContainsKey(request.Item.Key) || _limited.Contains(request.Item.Key)
                    || _commands.AcquireReady(request.Item) is not { } pin)
                {
                    continue;
                }

                var stop = new CancellationTokenSource();
                changed = true;
                try
                {
                    Renders++;
                    if (request.Item.Bounds.Intersects(_view!.Visible))
                    {
                        VisibleRenders++;
                    }

                    _work = new(request, pin, stop, _render(request.Item, pin.Value, stop.Token).AsTask());
                    break;
                }
                catch (Exception error)
                {
                    _errors[request.Item.Key] = (request.Item.Revision, error);
                    RefreshRequests();
                    stop.Dispose();
                    pin.Dispose();
                }
            }
        }

        return changed;
    }

    /// <summary>Borrows a completed result until the next advancement or disposal.</summary>
    /// <param name="request">Absolute placement and exact content identity.</param>
    /// <param name="result">The matching result on success.</param>
    /// <returns>Whether the result is available.</returns>
    public bool TryGetResult(VirtualScrollItem<TKey> request, [NotNullWhen(true)] out TResult? result)
        => _ring.TryGet(request.Column, request.Row, (request.Item.Key, request.Item.Revision), out result);

    /// <summary>Discards cached commands after their input resources retire, preserving the rendered image.</summary>
    /// <param name="key">A key whose next render needs fresh commands.</param>
    public void DiscardCommands(TKey key) => _commands.Remove(key);

    /// <summary>Gets the result state for an item without changing eviction order.</summary>
    /// <param name="key">The requested key.</param>
    /// <returns>Availability, or null outside the current demand.</returns>
    public VirtualItemState? GetState(TKey key)
    {
        foreach (VirtualScrollItem<TKey> request in _demand)
        {
            if (EqualityComparer<TKey>.Default.Equals(request.Item.Key, key))
            {
                if (ContainsResult(request))
                {
                    return VirtualItemState.Ready;
                }

                // A completed preload can have been displaced by a later result under byte pressure.
                if (_limited.Contains(key) || !_pending.Contains(request))
                {
                    return VirtualItemState.BudgetLimited;
                }

                if (_errors.ContainsKey(key))
                {
                    return VirtualItemState.Failed;
                }

                return _commands.StateOf(request.Item, out _) switch
                {
                    VirtualItemState.Failed => VirtualItemState.Failed,
                    VirtualItemState.BudgetLimited => VirtualItemState.BudgetLimited,
                    _ => VirtualItemState.Pending,
                };
            }
        }

        return null;
    }

    /// <summary>Gets a command or result preparation error.</summary>
    /// <param name="key">The failed request key.</param>
    /// <returns>The current preparation exception, if any.</returns>
    public Exception? GetError(TKey key)
    {
        if (_errors.TryGetValue(key, out (long Revision, Exception Error) failure))
        {
            return failure.Error;
        }

        foreach (VirtualScrollItem<TKey> request in _pending)
        {
            if (EqualityComparer<TKey>.Default.Equals(request.Item.Key, key))
            {
                _commands.StateOf(request.Item, out Exception? error);
                return error;
            }
        }

        return null;
    }

    /// <summary>Explicitly retries a failed or denied request.</summary>
    /// <param name="key">The requested key.</param>
    public void Retry(TKey key)
    {
        ObjectDisposedException.ThrowIf(_stop is not null, this);
        _commands.Retry(key);
        if (_errors.Remove(key) || _limited.Remove(key))
        {
            RefreshRequests();
            return;
        }

        foreach (VirtualScrollItem<TKey> request in _demand)
        {
            if (EqualityComparer<TKey>.Default.Equals(request.Item.Key, key) && !_pending.Contains(request) && !ContainsResult(request))
            {
                _pending.Add(request);
                RefreshRequests();
                return;
            }
        }
    }

    /// <summary>Stops and drains producers while preserving completed results for a transition.</summary>
    /// <returns>Completion after command pins and unfinished results have been released.</returns>
    public Task StopAsync() => _stop ??= DrainAsync();

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _ring.Dispose();
    }

    private static bool Matches(VirtualScrollItem<TKey> a, VirtualScrollItem<TKey> b)
        => a.Column == b.Column && a.Row == b.Row && a.Item.Revision == b.Item.Revision && EqualityComparer<TKey>.Default.Equals(a.Item.Key, b.Item.Key);

    private bool ContainsResult(VirtualScrollItem<TKey> request)
        => _ring.Contains(request.Column, request.Row, (request.Item.Key, request.Item.Revision));

    private async Task DrainAsync()
    {
        _work?.Stop.Cancel();
        await _commands.DisposeAsync().ConfigureAwait(false);
        if (_work is { } work)
        {
            await ((Task)work.Operation).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            Complete(work);
        }
    }

    private int CollectRequests(VirtualView view, IReadOnlyList<VirtualScrollItem<TKey>> requests)
    {
        // Stable partition: prepare visible items first, preserving caller priority in each group.
        for (int i = 0; i < requests.Count; i++)
        {
            VirtualScrollItem<TKey> request = requests[i];
            if (request.Item is not { Key: not null, Bounds.IsValid: true } item || !_positions.TryAdd(item.Key, i) || !_addresses.Add((request.Column, request.Row)))
            {
                throw new ArgumentException("Requests require valid bounds and unique keys and addresses.", nameof(requests));
            }

            if (item.Bounds.Intersects(view.Visible))
            {
                _nextDemand.Add(request);
            }
        }

        int visible = _nextDemand.Count;
        if (view.Preload != view.Visible)
        {
            for (int i = 0; i < requests.Count; i++)
            {
                VirtualScrollItem<TKey> request = requests[i];
                VirtualBounds bounds = request.Item.Bounds;
                if (!bounds.Intersects(view.Visible) && bounds.Intersects(view.Preload))
                {
                    _nextDemand.Add(request);
                }
            }
        }

        return visible;
    }

    private IReadOnlyList<VirtualScrollItem<TKey>> PublishVisible(ReadOnlySpan<VirtualScrollItem<TKey>> visible)
    {
        if (visible.IsEmpty)
        {
            _ring.SetVisibleRange(0, 0, 0, 0);
            return [];
        }

        long x = visible[0].Column, y = visible[0].Row;
        long right = x, bottom = y;
        foreach (VirtualScrollItem<TKey> request in visible)
        {
            x = Math.Min(x, request.Column);
            y = Math.Min(y, request.Row);
            right = Math.Max(right, request.Column);
            bottom = Math.Max(bottom, request.Row);
        }

        ulong width = unchecked((ulong)(right - x));
        ulong height = unchecked((ulong)(bottom - y));
        if (width >= (uint)_ring.Columns || height >= (uint)_ring.Rows)
        {
            throw new ArgumentException("The result ring must cover the visible window.", nameof(visible));
        }

        // Callers can retain the previous read-only snapshot across updates.
        VirtualScrollItem<TKey>[] snapshot = visible.ToArray();
        Array.Sort(snapshot, _paintOrder);
        _ring.SetVisibleRange(x, y, (int)width + 1, (int)height + 1);
        return Array.AsReadOnly(snapshot);
    }

    private int ComparePaintOrder(VirtualScrollItem<TKey> a, VirtualScrollItem<TKey> b)
    {
        int order = a.Item.Order.CompareTo(b.Item.Order);
        return order != 0 ? order : _positions[a.Item.Key].CompareTo(_positions[b.Item.Key]);
    }

    private void RefreshRequests() => _requests.Set(_pending, _errors, _limited);

    private void Complete(Work work)
    {
        _work = null;
        try
        {
            (TResult result, long bytes) = work.Operation.GetAwaiter().GetResult();
            bool transferred = false;
            try
            {
                if (!work.Stop.IsCancellationRequested)
                {
                    VirtualScrollItem<TKey> request = work.Request;
                    transferred = _ring.TryStore(request.Column, request.Row, (request.Item.Key, request.Item.Revision), result, bytes);
                    if (transferred)
                    {
                        for (int i = 0; i < _pending.Count; i++)
                        {
                            if (Matches(_pending[i], request))
                            {
                                _pending.RemoveAt(i);
                                break;
                            }
                        }
                    }
                    else
                    {
                        _limited.Add(request.Item.Key);
                    }
                }
            }
            finally
            {
                if (!transferred)
                {
                    result.Dispose();
                }
            }
        }
        catch (Exception error)
        {
            if (!work.Stop.IsCancellationRequested)
            {
                _errors[work.Request.Item.Key] = (work.Request.Item.Revision, error);
            }
        }
        finally
        {
            if (!work.Stop.IsCancellationRequested)
            {
                RefreshRequests();
            }

            work.Stop.Dispose();
            work.Pin.Dispose();
        }
    }

    private sealed record Work(VirtualScrollItem<TKey> Request, VirtualContent<TCommands> Pin, CancellationTokenSource Stop, Task<(TResult Result, long Bytes)> Operation);

    private sealed class Requests : IVirtualLayout<TKey>
    {
        private readonly List<VirtualItem<TKey>> _items = [];
        private readonly VirtualQueryPage<TKey> _singlePage;

        // The private command viewport consumes pages synchronously on this same owner.
        internal Requests()
        {
            _singlePage = new(_items, null);
        }

        public long Generation { get; private set; }

        public VirtualQueryPage<TKey> Query(VirtualBounds bounds, int maximumItems, object? continuation)
        {
            if (continuation is null && _items.Count <= maximumItems)
            {
                return _singlePage;
            }

            int start = continuation is int offset ? offset : 0;
            int end = Math.Min(start + maximumItems, _items.Count);
            return new(_items.GetRange(start, end - start), end == _items.Count ? null : end);
        }

        internal void Set(List<VirtualScrollItem<TKey>> pending, Dictionary<TKey, (long Revision, Exception Error)> errors, HashSet<TKey> limited)
        {
            _items.Clear();
            foreach (VirtualScrollItem<TKey> request in pending)
            {
                if (!errors.ContainsKey(request.Item.Key) && !limited.Contains(request.Item.Key))
                {
                    _items.Add(request.Item);
                }
            }

            Generation++;
        }
    }
}
