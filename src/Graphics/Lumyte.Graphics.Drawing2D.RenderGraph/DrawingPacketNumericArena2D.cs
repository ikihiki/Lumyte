using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingPacketNumericArena2D(IGraphicDevice device, GraphicsRendererStorage owner) : IDrawingPacketArena2D
{
    private readonly DrawingBufferArena2D<IGraphicsBuffer<Vector4>> _data = new(owner, 16UL, device.Caps.MaxBufferSize, Math.Max(device.Caps.StorageBufferOffsetAlignment, device.Caps.ArgumentTableBindingLimits.BufferRangeAlignment), capacity => device.CreateBuffer<Vector4>(new() { Count = capacity, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead }), nameof(Vector4));

    private readonly DrawingBufferArena2D<IGraphicsBuffer<Vector4>> _staging = new(owner, 16UL, device.Caps.MaxBufferSize, 1, capacity => device.CreateBuffer<Vector4>(new() { Count = capacity, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload }));

    public void TrimSpare()
    {
        _data.TrimSpare();
        _staging.TrimSpare();
    }

    public void Dispose()
    {
        _data.Dispose();
        _staging.Dispose();
    }

    internal Range Rent(ulong count, Func<Vector4[]> values)
    {
        DrawingBufferArena2D<IGraphicsBuffer<Vector4>>.Range storage = _data.Rent(count);
        try
        {
            return new(storage, _staging.Rent(count), count, values);
        }
        catch
        {
            storage.Dispose();
            throw;
        }
    }

    internal sealed class Range(
        DrawingBufferArena2D<IGraphicsBuffer<Vector4>>.Range storage,
        DrawingBufferArena2D<IGraphicsBuffer<Vector4>>.Range staging,
        ulong count,
        Func<Vector4[]> values) : DrawingPacketRange2D
    {
        private Func<Vector4[]>? _values = values;
        private DrawingBufferArena2D<IGraphicsBuffer<Vector4>>.Range? _staging = staging;

        internal BufferSlice<Vector4> Data => storage.Page.Buffer.SliceElements(storage.Offset, count);

        public override void Dispose()
        {
            storage.Dispose();
            _staging?.Dispose();
            _staging = null;
        }

        internal override async ValueTask UploadAsync(CancellationToken token)
        {
            IGraphicsBuffer<Vector4> upload = _staging!.Page.Buffer;
            if (!upload.IsMapped)
            {
                await upload.MapAsync(token).ConfigureAwait(false);
            }

            upload.SliceElements(_staging.Offset, count).CopyFrom(_values!());
        }

        internal override void EndUpload()
        {
            if (_staging?.Page.Buffer is { IsMapped: true } upload)
            {
                upload.Unmap();
            }
        }

        internal override void Declare(GraphicsPipelineBuilder builder, GraphicsPipelinePass pass, bool copy, HashSet<object> declared)
        {
            if (declared.Add(storage.Page.Buffer))
            {
                GraphicsPipelineBuffer<Vector4> data = builder.GetOrImportBuffer(storage.Page.Buffer, storage.Page.Initialized ? Read : default, "drawing2d.packet.data");
                pass.UseBufferCore(data, 0, data.Count, copy ? CopyWrite : Read, false, true, registerReference: false);
            }

            if (copy && declared.Add(_staging!.Page.Buffer))
            {
                GraphicsPipelineBuffer<Vector4> upload = builder.GetOrImportBuffer(_staging.Page.Buffer, new(PipelineStage.Host | PipelineStage.Copy, ResourceAccess.HostWrite | ResourceAccess.CopyRead), "drawing2d.packet.upload");
                pass.UseBufferCore(upload, 0, upload.Count, CopyRead, false, true, registerReference: false);
            }
        }

        internal override void Copy(IGraphicsCommandBuffer commands)
        {
            commands.CopyBuffer(_staging!.Page.Buffer.SliceElements(_staging.Offset, count), Data);
            Recorded = true;
        }

        internal override void Complete()
        {
            if (Recorded)
            {
                Resident = true;
                storage.Page.Initialized = true;
                _values = null;
                _staging?.Dispose();
                _staging = null;
            }
        }
    }
}
