using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingPacketNumericArena2D(IGraphicDevice device, GraphicsRendererStorage owner) : IDisposable
{
    private readonly List<Page> _pages = [];

    public void Dispose()
    {
        foreach (Page page in _pages)
        {
            page.Data.Dispose();
            page.Upload.Dispose();
            page.Budget.Dispose();
        }

        _pages.Clear();
    }

    internal Range Rent(ulong count, Func<System.Numerics.Vector4[]> values)
    {
        ulong stride = 16UL;
        ulong bytesAlignment = Math.Max(device.Caps.StorageBufferOffsetAlignment, device.Caps.ArgumentTableBindingLimits.BufferRangeAlignment);
        ulong alignment = Math.Max(1, bytesAlignment / Gcd(bytesAlignment, stride));
        foreach (Page page in _pages)
        {
            if (page.Free.Rent(count, alignment) is { } offset)
            {
                return new(page, offset, count, values);
            }
        }

        ulong maximum = device.Caps.MaxBufferSize / stride;
        ulong capacity = Math.Max(count, Math.Min(maximum, 65536 / stride));
        if (capacity > maximum)
        {
            throw new NotSupportedException("A packet stream exceeds the device buffer capacity.");
        }

        long bytes = checked((long)(capacity * stride * 2) + 256);
        IDisposable budget = owner.ReserveRecording(bytes);
        IGraphicsBuffer<System.Numerics.Vector4>? upload = null, data = null;
        try
        {
            upload = device.CreateBuffer<System.Numerics.Vector4>(new() { Count = capacity, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
            data = device.CreateBuffer<System.Numerics.Vector4>(new() { Count = capacity, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead });
            var page = new Page(upload, data, budget, capacity);
            _pages.Add(page);
            if (GraphicsAllocationProfiling.Log.IsEnabled())
            {
                GraphicsAllocationProfiling.Log.PacketPageCreated("Vector4", capacity, bytes);
            }

            return new(page, page.Free.Rent(count, alignment)!.Value, count, values);
        }
        catch
        {
            data?.Dispose();
            upload?.Dispose();
            budget.Dispose();
            throw;
        }
    }

    private static ulong Gcd(ulong first, ulong second)
    {
        while (second != 0)
        {
            (first, second) = (second, first % second);
        }

        return first;
    }

    internal sealed class Page(IGraphicsBuffer<System.Numerics.Vector4> upload, IGraphicsBuffer<System.Numerics.Vector4> data, IDisposable budget, ulong capacity)
    {
        internal IGraphicsBuffer<System.Numerics.Vector4> Upload { get; } = upload;

        internal IGraphicsBuffer<System.Numerics.Vector4> Data { get; } = data;

        internal IDisposable Budget { get; } = budget;

        internal DrawingPacketRanges2D Free { get; } = new(capacity);

        internal bool Initialized { get; set; }
    }

    internal sealed class Range(Page page, ulong offset, ulong count, Func<System.Numerics.Vector4[]> values) : DrawingPacketRange2D
    {
        private Func<System.Numerics.Vector4[]>? _values = values;
        private bool _disposed;

        internal BufferSlice<System.Numerics.Vector4> Data => page.Data.SliceElements(offset, count);

        public override void Dispose()
        {
            if (!_disposed)
            {
                page.Free.Return(offset, count);
                _disposed = true;
            }
        }

        internal override async ValueTask UploadAsync(CancellationToken token)
        {
            await page.Upload.MapAsync(token).ConfigureAwait(false);
            try
            {
                page.Upload.SliceElements(offset, count).CopyFrom(_values!());
            }
            finally
            {
                page.Upload.Unmap();
            }
        }

        internal override void Declare(GraphicsPipelineBuilder builder, GraphicsPipelinePass pass, bool copy, HashSet<object> declared)
        {
            if (declared.Add(page.Data))
            {
                GraphicsPipelineBuffer<System.Numerics.Vector4> data = builder.GetOrImportBuffer(page.Data, page.Initialized ? Read : default, "drawing2d.packet.data");
                pass.UseBufferCore(data, 0, data.Count, copy ? CopyWrite : Read, false, true, registerReference: false);
            }

            if (copy && declared.Add(page.Upload))
            {
                GraphicsPipelineBuffer<System.Numerics.Vector4> upload = builder.GetOrImportBuffer(page.Upload, new(PipelineStage.Host | PipelineStage.Copy, ResourceAccess.HostWrite | ResourceAccess.CopyRead), "drawing2d.packet.upload");
                pass.UseBufferCore(upload, 0, upload.Count, CopyRead, false, true, registerReference: false);
            }
        }

        internal override void Copy(IGraphicsCommandBuffer commands)
        {
            commands.CopyBuffer(page.Upload.SliceElements(offset, count), Data);
            Recorded = true;
        }

        internal override void Complete()
        {
            if (Recorded)
            {
                Resident = true;
                page.Initialized = true;
                _values = null;
            }
        }
    }
}
