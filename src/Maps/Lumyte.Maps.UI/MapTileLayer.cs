using System.Diagnostics;
using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.UI;

namespace Lumyte.Maps.UI;

/// <summary>Owns a single session's tile producers for the lifetime of the host's device.</summary>
internal sealed class MapTileLayer : IUiImageLayer
{
    private readonly IGraphicDevice _device;
    private readonly MapSession _map;
    private readonly MapTileLayerOptions _options;
    private readonly DirectDrawingTileRasterizer2D _rasterizer;
    private readonly TextDrawingContext2D _text;
    private readonly MapTileViewport _viewport;

    internal MapTileLayer(IGraphicDevice device, MapSession map, MapTileLayerOptions options)
    {
        _device = device;
        _map = map;
        _options = options;
        _rasterizer = new(device, options.RendererRetention);
        try
        {
            _text = new(device);
            _viewport = map.CreateTileViewport(_text, _rasterizer, options.Viewport);
        }
        catch
        {
            _text?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _rasterizer.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw;
        }
    }

    public UiImageLayerFrame? Acquire(Matrix3x2 placement)
    {
        if (_map.IsStopping || placement.M11 <= 0 || placement.M22 <= 0)
        {
            return null;
        }

        long start = Stopwatch.GetTimestamp();
        long before = _options.FrameCompleted is null ? 0 : GC.GetAllocatedBytesForCurrentThread();
        var scale = new Vector2(placement.M11, placement.M22);
        MapTileFrameLease lease = _viewport.AcquireFrame(placement.Translation / scale, scale, TextureFormat.Rgba8Srgb);
        return new Frame(lease, placement, _map.Camera, _map.ViewportSize, _options.FrameCompleted, start, before);
    }

    public void OnSubmitted() => _viewport.OnFrameSubmitted();

    public void Dispose()
    {
        _viewport.DisposeAsync().AsTask().GetAwaiter().GetResult();
        try
        {
            _rasterizer.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        catch when (_device.Status == GraphicsDeviceStatus.Lost)
        {
            // Loss notification alone does not authorize destruction. The backend
            // confirms host/native retirement before quarantined work is released.
            _device.WaitForRetirementAsync().AsTask().GetAwaiter().GetResult();
            _rasterizer.ReleaseAfterDeviceRetirement();
            _rasterizer.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        _text.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    internal void Disconnect() => _viewport.Disconnect();

    private sealed class Frame : UiImageLayerFrame
    {
        private readonly MapTileFrameLease _lease;
        private readonly Action<MapTilePresentation>? _observer;
        private readonly MapTilePresentation _snapshot;

        internal Frame(MapTileFrameLease lease, Matrix3x2 transform, MapCamera camera, Vector2 size, Action<MapTilePresentation>? observer, long start, long before)
        {
            _lease = lease;
            _observer = observer;
            if (observer is not null)
            {
                _snapshot = new(camera, transform, size, lease.Frame.Statistics(), start, Stopwatch.GetElapsedTime(start).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - before, default);
            }
        }

        public override ReadOnlyMemory<DrawingImagePlacement2D> Images => _lease.Frame.Images;

        public override void Complete(UiImageLayerTiming timing)
        {
            _lease.Complete();
            _observer?.Invoke(_snapshot with { Timing = timing });
        }

        public override void Dispose() => _lease.Dispose();
    }
}
