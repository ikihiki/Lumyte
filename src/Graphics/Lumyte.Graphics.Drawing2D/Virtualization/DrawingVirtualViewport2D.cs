using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Lumyte.Virtualization;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Coordinates asynchronous CPU preparation, serialized image production and owner-only result publication.</summary>
/// <remarks>Serialize owner calls. Sources produce immutable scenes, never live UI elements. The rasterizer is borrowed.</remarks>
/// <typeparam name="TKey">Stable content identity.</typeparam>
/// <typeparam name="TMetadata">Application metadata copied alongside completed images.</typeparam>
public sealed class DrawingVirtualViewport2D<TKey, TMetadata> : IAsyncDisposable
    where TKey : notnull
{
    private readonly DemandLayout _layout = new();
    private readonly VirtualViewport<TKey, DrawingVirtualContent2D<TMetadata>> _commands;
    private readonly DrawingVirtualSurface2D<TKey> _images;
    private readonly IDrawingImageRasterizer2D _rasterizer;
    private readonly DrawingImageBudget2D _imageBudget;
    private readonly Func<CancellationToken, Task> _nextFrame;
    private readonly Dictionary<TKey, (long Revision, TMetadata Metadata, int Regions)> _metadata = [];
    private readonly Dictionary<TKey, (long Revision, Exception Error)> _errors = [];
    private readonly HashSet<TKey> _limited = [];
    private readonly int _maxEntries;
    private DrawingVirtualRequest2D<TKey>[] _requests = [];
    private Work? _work;
    private Task? _stop;
    private bool _stopping;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="DrawingVirtualViewport2D{TKey,TMetadata}"/> class.</summary>
    /// <param name="source">Borrowed immutable CPU scene producer.</param>
    /// <param name="rasterizer">Borrowed serialized image worker; keep it and its device alive through all frame reads.</param>
    /// <param name="options">CPU and combined image charge bounds.</param>
    /// <param name="nextFrame">Optional cancellation-aware submission admission callback.</param>
    public DrawingVirtualViewport2D(IVirtualContentSource<TKey, DrawingVirtualContent2D<TMetadata>> source, IDrawingImageRasterizer2D rasterizer, DrawingVirtualViewportOptions2D? options = null, Func<CancellationToken, Task>? nextFrame = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(rasterizer);
        options ??= new();
        _maxEntries = Math.Min(options.MaxEntries, options.Commands.MaxEntries);
        _imageBudget = options.ImageBudget ?? new DrawingImageBudget2D(options.MaxImageBytes);
        _images = new(_imageBudget, _maxEntries, options.MaxCachedImageBytes);
        _commands = new(_layout, source, options.Commands);
        _imageBudget.Released += SignalWorkAvailable;
        _commands.WorkCompleted += SignalWorkAvailable;
        _rasterizer = rasterizer;
        _nextFrame = nextFrame ?? (_ => Task.CompletedTask);
    }

    /// <summary>Occurs asynchronously when an owner advancement can collect work or retry image admission. Post UI requests through a dispatcher.</summary>
    public event Action? WorkAvailable;

    /// <summary>Gets CPU content charges including pinned inputs.</summary>
    public long CommandBytes => _commands.CpuBytes;

    /// <summary>Gets active CPU preparation reservations.</summary>
    public long ReservedCommandBytes => _commands.ReservedBytes;

    /// <summary>Gets image charges including active production and retired frame pins.</summary>
    public long ImageBytes => _images.ChargedBytes;

    /// <summary>Gets CPU preparations started.</summary>
    public long CommandBuilds => _commands.Builds;

    /// <summary>Gets ongoing CPU preparations.</summary>
    public int ActiveBuilds => _commands.ActiveBuilds;

    /// <summary>Gets completed cache entries in this generation.</summary>
    public int CachedCount => _images.Count;

    /// <summary>Gets local completed-image storage, excluding retired frame pins.</summary>
    public long CachedImageBytes => _images.ResidentBytes;

    /// <summary>Gets demand entries without a ready image, including denied or failed work.</summary>
    public int OutstandingCount => _requests.Count(request => !_images.Contains(request.Key, request.Revision));

    /// <summary>Gets image jobs admitted while their content was visible.</summary>
    public long VisibleRenders { get; private set; }

    /// <summary>Gets actual rasterization jobs admitted.</summary>
    public long Renders { get; private set; }

    /// <summary>Gets a value indicating whether an image operation is still owned, including completed work awaiting collection.</summary>
    public bool IsRendering => _work is not null;

    /// <summary>Replaces bounded demand in content coordinates while preserving stable key/revision content.</summary>
    /// <param name="view">Nested visible, preload and retention bounds.</param>
    /// <param name="requests">Unique bounded requests in painter order with valid content-space bounds.</param>
    public void Update(VirtualView view, IReadOnlyList<DrawingVirtualRequest2D<TKey>> requests)
    {
        ObjectDisposedException.ThrowIf(_stopping, this);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(requests.Count, _maxEntries);
        if (!view.Visible.IsValid || !view.Preload.IsValid || !view.Retention.IsValid || !view.Preload.Contains(view.Visible) || !view.Retention.Contains(view.Preload))
        {
            throw new ArgumentException("Viewport regions must be finite and nested.", nameof(view));
        }

        if (requests.Any(request => request is null))
        {
            throw new ArgumentException("Demand must not contain null descriptors.", nameof(requests));
        }

        DrawingVirtualRequest2D<TKey>[] next = requests.Select(request => request with { Visible = request.ContentBounds.Intersects(view.Visible) }).ToArray();
        if (next.Any(request => !request.ContentBounds.IsValid))
        {
            throw new ArgumentException("Requests require finite content-space bounds.", nameof(requests));
        }

        _images.Update(next);
        _requests = next;
        _layout.Replace(next);
        _commands.Update(view);
        if (_work is { } work && !IsCurrent(work.Request))
        {
            work.Stop.Cancel();
        }

        foreach (TKey key in _errors.Keys.ToArray())
        {
            if (!next.Any(request => EqualityComparer<TKey>.Default.Equals(request.Key, key) && request.Revision == _errors[key].Revision))
            {
                _errors.Remove(key);
            }
        }
    }

    /// <summary>Collects results and admits bounded work without waiting for preparation or GPU completion.</summary>
    /// <param name="budget">Cooperative owner-thread processing budget.</param>
    public void Advance(TimeSpan budget)
    {
        ObjectDisposedException.ThrowIf(_stopping, this);
        ArgumentOutOfRangeException.ThrowIfLessThan(budget, TimeSpan.Zero);
        long started = Stopwatch.GetTimestamp();
        bool progressed = _commands.Advance(TimeSpan.FromTicks(budget.Ticks / 2));
        Collect();
        foreach (TKey key in _metadata.Keys.ToArray())
        {
            if (!_images.TryGet(key, _metadata[key].Revision, out _))
            {
                _metadata.Remove(key);
            }
        }

        if (_work is not null)
        {
            return;
        }

        _limited.Clear();
        foreach (DrawingVirtualRequest2D<TKey> request in _requests.OrderByDescending(request => request.Visible))
        {
            if (Stopwatch.GetElapsedTime(started) >= budget)
            {
                break;
            }

            if (_images.TryGet(request.Key, request.Revision, out _) || _errors.ContainsKey(request.Key))
            {
                continue;
            }

            var item = new VirtualItem<TKey>(request.Key, request.Revision, request.ContentBounds, 0);
            VirtualContent<DrawingVirtualContent2D<TMetadata>>? pin = _commands.AcquireReady(item);
            if (pin is null)
            {
                continue;
            }

            DrawingVirtualContent2D<TMetadata> content = pin.Value;
            DrawingImageReservation2D? reservation;
            try
            {
                reservation = _images.TryReserve(DrawingImageBudget2D.EstimateBytes(content.Width, content.Height, content.Format));
            }
            catch (Exception error)
            {
                pin.Dispose();
                _errors[request.Key] = (request.Revision, error);
                continue;
            }

            if (reservation is null)
            {
                _limited.Add(request.Key);
                pin.Dispose();
                continue;
            }

            var stop = new CancellationTokenSource();
            Task<(DrawingVirtualImage2D Image, int Regions)> operation = Task.Run(() => _rasterizer.RenderOwnedAsync(content.Scene, content.Width, content.Height, content.Format, reservation, _nextFrame, stop.Token));
            _work = new(request, pin, stop, operation);
            _ = operation.ContinueWith(_ => SignalWorkAvailable(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            Renders++;
            if (request.Visible)
            {
                VisibleRenders++;
            }

            break;
        }

        if (progressed && _work is null)
        {
            // A cooperative query or synchronous CPU publication may use this turn
            // before image admission. Request one owner continuation, not a busy wait.
            SignalWorkAvailable();
        }
    }

    /// <summary>Captures only completed visible images and reports missing requests.</summary>
    /// <returns>A pinned frame to retain through presentation completion.</returns>
    public DrawingVirtualFrame2D AcquireFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _images.AcquireFrame();
    }

    /// <summary>Looks up a borrowed completed image until the next owner mutation.</summary>
    /// <param name="key">The stable key.</param>
    /// <param name="revision">Exact content revision.</param>
    /// <param name="image">The borrowed image on success.</param>
    /// <returns>Whether a completed image is available.</returns>
    public bool TryGetImage(TKey key, long revision, [NotNullWhen(true)] out DrawingVirtualImage2D? image)
        => _images.TryGet(key, revision, out image);

    /// <summary>Gets whether the owned raster operation belongs to this key.</summary>
    /// <param name="key">The stable key.</param>
    /// <returns>Whether that key has an owned image operation.</returns>
    public bool IsRenderingKey(TKey key) => _work is { } work && EqualityComparer<TKey>.Default.Equals(work.Request.Key, key);

    /// <summary>Gets the completed image's region count.</summary>
    /// <param name="key">Stable image key.</param>
    /// <param name="revision">Exact producing revision.</param>
    /// <returns>The region count, or zero if not cached.</returns>
    public int GetRegions(TKey key, long revision)
        => _images.Contains(key, revision) && _metadata.TryGetValue(key, out (long Revision, TMetadata Metadata, int Regions) value) && value.Revision == revision ? value.Regions : 0;

    /// <summary>Looks up metadata for an exact completed image revision.</summary>
    /// <param name="key">The stable key.</param>
    /// <param name="revision">The exact revision.</param>
    /// <param name="metadata">Application metadata on success.</param>
    /// <returns>Whether the image and metadata are ready.</returns>
    public bool TryGetMetadata(TKey key, long revision, [MaybeNullWhen(false)] out TMetadata metadata)
    {
        if (_images.TryGet(key, revision, out _) && _metadata.TryGetValue(key, out (long Revision, TMetadata Metadata, int Regions) entry) && entry.Revision == revision)
        {
            metadata = entry.Metadata;
            return true;
        }

        metadata = default;
        return false;
    }

    /// <summary>Gets current availability without substituting stale image content.</summary>
    /// <param name="key">The requested key.</param>
    /// <returns>Current state, or null outside demand.</returns>
    public VirtualItemState? GetState(TKey key)
    {
        DrawingVirtualRequest2D<TKey>? request = _requests.FirstOrDefault(request => EqualityComparer<TKey>.Default.Equals(request.Key, key));
        if (request is null)
        {
            return null;
        }

        if (_images.TryGet(key, request.Revision, out _))
        {
            return VirtualItemState.Ready;
        }

        return _errors.ContainsKey(key) ? VirtualItemState.Failed : _limited.Contains(key) ? VirtualItemState.BudgetLimited
            : _commands.GetState(key) is VirtualItemState.Failed or VirtualItemState.BudgetLimited ? _commands.GetState(key) : VirtualItemState.Pending;
    }

    /// <summary>Gets the most recent preparation or image-production error.</summary>
    /// <param name="key">The requested key.</param>
    /// <returns>The error, or null.</returns>
    public Exception? GetError(TKey key)
    {
        if (_errors.TryGetValue(key, out (long Revision, Exception Error) error))
        {
            return error.Error;
        }

        using VirtualVisibleSnapshot<TKey, DrawingVirtualContent2D<TMetadata>> visible = _commands.AcquireVisible();
        return visible.Items.FirstOrDefault(item => EqualityComparer<TKey>.Default.Equals(item.Item.Key, key))?.Error;
    }

    /// <summary>Allows explicit retry after a producer or renderer error.</summary>
    /// <param name="key">The stable key.</param>
    public void Retry(TKey key)
    {
        ObjectDisposedException.ThrowIf(_stopping, this);
        _errors.Remove(key);
        _commands.Retry(key);
    }

    /// <summary>Cancels and drains preparation while preserving completed images for a fallback generation.</summary>
    /// <returns>Completion after all producers and their input pins have returned.</returns>
    public Task StopAsync()
    {
        _stopping = true;
        if (_stop is null || _stop.IsFaulted || _stop.IsCanceled)
        {
            _stop = DrainAsync();
        }

        return _stop;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _disposed = true;
        _commands.WorkCompleted -= SignalWorkAvailable;
        _imageBudget.Released -= SignalWorkAvailable;
        _images.Dispose();
        _metadata.Clear();
        _errors.Clear();
        _requests = [];
    }

    private void SignalWorkAvailable()
    {
        foreach (Action subscriber in WorkAvailable?.GetInvocationList() ?? [])
        {
            try
            {
                subscriber();
            }
            catch (Exception error)
            {
                Trace.TraceError("Virtual drawing completion notification failed: {0}", error);
            }
        }
    }

    private bool IsCurrent(DrawingVirtualRequest2D<TKey> request)
        => _requests.Any(current => EqualityComparer<TKey>.Default.Equals(current.Key, request.Key) && current.Revision == request.Revision);

    private void Collect()
    {
        if (_work is not { Operation.IsCompleted: true } work)
        {
            return;
        }

        if (!work.Handled)
        {
            if (work.Operation.IsCompletedSuccessfully)
            {
                (DrawingVirtualImage2D image, int regions) = work.Operation.Result;
                bool adopted = false;
                if (!_stopping)
                {
                    try
                    {
                        adopted = _images.TryPublish(work.Request.Key, work.Request.Revision, image);
                    }
                    catch (ArgumentException error)
                    {
                        if (IsCurrent(work.Request))
                        {
                            _errors[work.Request.Key] = (work.Request.Revision, error);
                        }
                    }
                }

                if (adopted)
                {
                    _metadata[work.Request.Key] = (work.Request.Revision, work.Pin.Value.Metadata, regions);
                }
                else
                {
                    image.Dispose();
                }
            }
            else
            {
                try
                {
                    _ = work.Operation.GetAwaiter().GetResult();
                }
                catch (OperationCanceledException) when (work.Stop.IsCancellationRequested)
                {
                }
                catch (Exception error)
                {
                    if (!_stopping && IsCurrent(work.Request))
                    {
                        _errors[work.Request.Key] = (work.Request.Revision, error);
                    }
                }
            }

            work.Handled = true;
        }

        work.Pin.Dispose();
        work.Stop.Dispose();
        _work = null;
    }

    private async Task DrainAsync()
    {
        _work?.Stop.Cancel();
        await _commands.DisposeAsync().ConfigureAwait(false);
        if (_work is { } work)
        {
            await ((Task)work.Operation).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            Collect();
        }
    }

    private sealed class Work(DrawingVirtualRequest2D<TKey> request, VirtualContent<DrawingVirtualContent2D<TMetadata>> pin, CancellationTokenSource stop, Task<(DrawingVirtualImage2D Image, int Regions)> operation)
    {
        internal DrawingVirtualRequest2D<TKey> Request { get; } = request;

        internal VirtualContent<DrawingVirtualContent2D<TMetadata>> Pin { get; } = pin;

        internal CancellationTokenSource Stop { get; } = stop;

        internal Task<(DrawingVirtualImage2D Image, int Regions)> Operation { get; } = operation;

        internal bool Handled { get; set; }
    }

    private sealed class DemandLayout : IVirtualLayout<TKey>
    {
        private DrawingVirtualRequest2D<TKey>[] _requests = [];

        public long Generation { get; private set; }

        public VirtualQueryPage<TKey> Query(VirtualBounds bounds, int maximumItems, object? continuation)
        {
            int index = continuation is int cursor ? cursor : 0;
            var items = new List<VirtualItem<TKey>>();
            while (index < _requests.Length && items.Count < maximumItems)
            {
                DrawingVirtualRequest2D<TKey> request = _requests[index];
                if (request.ContentBounds.Intersects(bounds))
                {
                    items.Add(new(request.Key, request.Revision, request.ContentBounds, index));
                }

                index++;
            }

            return new(items, index < _requests.Length ? index : null);
        }

        internal void Replace(DrawingVirtualRequest2D<TKey>[] requests)
        {
            _requests = requests;
            Generation++;
        }
    }
}
