using System.Buffers;
using System.Collections.Concurrent;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Virtualization;

namespace Lumyte.Maps;

/// <summary>Owns per-tile preparation, result rings, camera placement and zoom transitions for one map.</summary>
/// <remarks>Call Advance after MapSession.Advance on the serialized owner. Signal submissions from the
/// presenter. Drain outstanding presentation reads before disposing the viewport.</remarks>
public sealed partial class MapTileViewport : IAsyncDisposable
{
    private readonly MapSession _map;
    private readonly TextDrawingContext2D _text;
    private readonly IDrawingTileRasterizer2D _rasterizer;
    private readonly MapTileViewportOptions _options;
    private readonly VirtualScrollRanges _ranges;
    private readonly ArrayBufferWriter<DrawingImagePlacement2D> _placements = new(16);
    private readonly ConcurrentQueue<IGraphicsTexture> _retired = new();
    private bool _started;
    private Generation? _active;
    private Generation? _fallback;
    private TaskCompletionSource? _nextFrame;
    private Task? _stop;
    private Task? _dispose;

    internal MapTileViewport(MapSession map, TextDrawingContext2D text, IDrawingTileRasterizer2D rasterizer, MapTileViewportOptions options, int preload)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCommandBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTileCommandBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxLabelsPerTile);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxConcurrentBuilds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxRegionsPerFrame);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxImageBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(options.RetentionRadius);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.AdvanceBudget, TimeSpan.Zero);
        int retention = Math.Max(preload, options.RetentionRadius);
        _ranges = new(preload, preload, retention, retention);
        _map = map;
        _text = text;
        _rasterizer = rasterizer;
        _options = options;
    }

    internal bool IsDisposed => _dispose is { IsCompletedSuccessfully: true };

    internal bool IsStopped => _stop is { IsCompleted: true };

    /// <summary>Admits local work and publishes each completed image without waiting for other tiles.</summary>
    /// <param name="offset">Logical origin of the map in the target.</param>
    /// <param name="scale">Physical pixels per logical unit.</param>
    /// <param name="format">Sampleable target color format.</param>
    /// <returns>Borrowed image placements and current progress.</returns>
    public MapTileFrame Advance(Vector2 offset, float scale, TextureFormat format)
    {
        EnsureNoBorrow();
        return AdvanceCore(offset, scale, format);
    }

    /// <summary>Allows the worker to submit its next region after the foreground frame has been submitted.</summary>
    public void OnFrameSubmitted() => Interlocked.Exchange(ref _nextFrame, null)?.TrySetResult();

    /// <summary>Releases evicted images after presentation has finished reading and replaced its previous bindings.</summary>
    public void ReleaseRetired()
    {
        EnsureNoBorrow();
        while (_retired.TryDequeue(out IGraphicsTexture? image))
        {
            image.Dispose();
        }
    }

    /// <summary>Inspects a requested tile on the owner after advancing.</summary>
    /// <param name="id">Source coordinates, including wrapped copies.</param>
    /// <param name="error">The current acquisition or preparation exception, when available.</param>
    /// <returns>The tile state, or null outside the requested source set.</returns>
    public MapTileState? GetState(MapTileId id, out Exception? error)
    {
        ObjectDisposedException.ThrowIf(_stop is not null, this);
        id = id.Normalize();
        MapTileState? source = _map.TileSourceState(id, out error);
        return source == MapTileState.Preparing && _active is not null ? _active.GetState(id, out error) : source;
    }

    /// <summary>Retries a failed source request, command build or image render.</summary>
    /// <param name="id">Tile to retry. X is normalized before lookup.</param>
    public void Retry(MapTileId id)
    {
        ObjectDisposedException.ThrowIf(_stop is not null, this);
        id = id.Normalize();
        _active?.Retry(id);
        _map.RetryTileSource(id);
    }

    /// <summary>Stops producers and allows another viewport to attach to the same session.
    /// Existing borrows remain valid. Dispose the old viewport after those reads finish.</summary>
    /// <remarks>Invoke on the serialized map owner when a tiled element is unmounted.</remarks>
    public void Disconnect() => _map.Disconnect(this);

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        EnsureNoBorrow();
        return new(_dispose ??= DisposeCoreAsync());
    }

    internal Task StopAsync() => _stop ??= _active?.StopAsync() ?? Task.CompletedTask;

    private MapTileFrame AdvanceCore(Vector2 offset, float scale, TextureFormat format)
    {
        ObjectDisposedException.ThrowIf(_stop is not null, this);
        View view = _map.GetTileView(offset, scale, format);
        if (_active is not null && !_active.Matches(view))
        {
            // Never overlap two generations on the same text context or renderer.
            if (!_active.StopAsync().IsCompleted)
            {
                Generation? previous = _fallback ?? _active;
                return new() { Images = previous.Placements(view), Pending = 1 };
            }

            if (_active.CanReuse(view) && _active.ReadyCount > 0 && (_fallback is null || _active.Frame.IsComplete))
            {
                _fallback?.Dispose();
                _fallback = _active;
            }
            else
            {
                _active.Dispose();
            }

            _active = null;
        }

        if (_fallback is not null && !_fallback.CanReuse(view))
        {
            _fallback.Dispose();
            _fallback = null;
        }

        if (_active is null)
        {
            Generation? geometry = _fallback?.CanOverlay(view) == true ? _fallback : null;
            _active = new(this, view, !_started, geometry);
            if (geometry is not null)
            {
                _fallback = null;
            }

            _started = true;
        }

        MapTileFrame frame = _active.Advance(view, _fallback);
        if (frame.IsComplete && _fallback is not null)
        {
            _fallback.Dispose();
            _fallback = null;
        }

        return frame;
    }

    private async Task DisposeCoreAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _active?.Dispose();
        _fallback?.Dispose();
        _placements.Clear();
        ReleaseRetired();
    }

    private Task WaitForFrameAsync(CancellationToken token)
    {
        if (_options.Unpaced)
        {
            return Task.CompletedTask;
        }

        var frame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Volatile.Write(ref _nextFrame, frame);
        return frame.Task.WaitAsync(token);
    }

    internal readonly record struct View(MapCamera Camera, int Zoom, Vector2 Size, Vector2 Offset, float Scale, TextureFormat Format, MapTileSet Tiles, MapStyle Style)
    {
        internal double Edge { get; } = MapTileLayout.Edge(Camera.Zoom, Zoom);

        internal (int Columns, int Rows) RingSize(VirtualScrollRanges ranges)
        {
            int world = 1 << Zoom;
            int columns = checked((int)Math.Min(world, Math.Ceiling(Size.X / Edge) + 1 + (2 * ranges.RetentionX)));
            int rows = checked((int)Math.Min(world, Math.Ceiling(Size.Y / Edge) + 1 + (2 * ranges.RetentionY)));
            return (columns, rows);
        }
    }
}
