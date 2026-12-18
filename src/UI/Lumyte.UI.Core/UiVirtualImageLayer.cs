using System.Diagnostics;
using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Virtualization;

namespace Lumyte.UI;

/// <summary>Connects owner-side UI viewport demand to the shared Drawing2D virtual image system.</summary>
/// <remarks>The viewport is borrowed. Dispose it asynchronously after removing this layer and draining presentation frames.</remarks>
/// <typeparam name="TKey">Stable model identity, independent of scroll offset.</typeparam>
/// <typeparam name="TMetadata">Application metadata carried by completed images.</typeparam>
public sealed class UiVirtualImageLayer<TKey, TMetadata> : IUiImageLayer
    where TKey : notnull
{
    private readonly DrawingVirtualViewport2D<TKey, TMetadata> _viewport;
    private readonly TimeSpan _advanceBudget;
    private readonly Action? _submitted;
    private readonly IUiDispatcher? _dispatcher;
    private readonly Action? _requestFrame;
    private int _queued;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="UiVirtualImageLayer{TKey,TMetadata}"/> class.</summary>
    /// <param name="viewport">Borrowed shared drawing viewport.</param>
    /// <param name="advanceBudget">Positive cooperative UI owner budget per acquisition.</param>
    /// <param name="submitted">Optional frame-admission notification, not a GPU-completion signal.</param>
    public UiVirtualImageLayer(DrawingVirtualViewport2D<TKey, TMetadata> viewport, TimeSpan advanceBudget, Action? submitted = null)
    {
        ArgumentNullException.ThrowIfNull(viewport);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(advanceBudget, TimeSpan.Zero);
        _viewport = viewport;
        _advanceBudget = advanceBudget;
        _submitted = submitted;
    }

    /// <summary>Initializes a new instance of the <see cref="UiVirtualImageLayer{TKey,TMetadata}"/> class with owner-dispatched wakeups.</summary>
    /// <param name="viewport">Borrowed shared drawing viewport.</param>
    /// <param name="advanceBudget">Positive owner processing budget.</param>
    /// <param name="dispatcher">Borrowed owner dispatcher.</param>
    /// <param name="requestFrame">Owner-thread drawing invalidation callback.</param>
    /// <param name="submitted">Optional submission-admission notification.</param>
    public UiVirtualImageLayer(DrawingVirtualViewport2D<TKey, TMetadata> viewport, TimeSpan advanceBudget, IUiDispatcher dispatcher, Action requestFrame, Action? submitted = null)
        : this(viewport, advanceBudget, submitted)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(requestFrame);
        _dispatcher = dispatcher;
        _requestFrame = requestFrame;
        _viewport.WorkAvailable += QueueFrame;
    }

    /// <summary>Supplies demand from one committed UI layout snapshot without invoking controls on workers.</summary>
    /// <param name="view">Double-precision model-space visible, preload and retention bounds.</param>
    /// <param name="requests">Stable identities, rasterization revisions and layer-local placements.</param>
    public void Update(VirtualView view, IReadOnlyList<DrawingVirtualRequest2D<TKey>> requests)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _viewport.Update(view, requests);
        QueueFrame();
    }

    /// <inheritdoc/>
    public UiImageLayerFrame Acquire(Matrix3x2 placement)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _viewport.Advance(_advanceBudget);
        DrawingVirtualFrame2D frame = _viewport.AcquireFrame();
        try
        {
            return new UiVirtualImageLayerFrame(frame, placement);
        }
        catch
        {
            frame.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public void OnSubmitted()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _submitted?.Invoke();
    }

    /// <summary>Disconnects this adapter without blocking on or disposing the borrowed producer.</summary>
    public void Dispose()
    {
        _disposed = true;
        _viewport.WorkAvailable -= QueueFrame;
    }

    private void QueueFrame()
    {
        if (_dispatcher is not null && !_disposed && Interlocked.CompareExchange(ref _queued, 1, 0) == 0)
        {
            _ = DispatchFrameAsync();
        }
    }

    private async Task DispatchFrameAsync()
    {
        try
        {
            await _dispatcher!.InvokeAsync(() =>
            {
                Interlocked.Exchange(ref _queued, 0);
                if (!_disposed)
                {
                    _requestFrame!();
                }
            }).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            Interlocked.Exchange(ref _queued, 0);
        }
        catch (Exception error)
        {
            Interlocked.Exchange(ref _queued, 0);
            Trace.TraceError("Virtual UI frame dispatch failed: {0}", error);
        }
    }
}
