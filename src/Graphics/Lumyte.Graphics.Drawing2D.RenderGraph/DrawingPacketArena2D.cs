using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingPacketArena2D<T>(IGraphicDevice device, GraphicsRendererStorage owner, ShaderArtifact artifact, bool compact = false) : IDrawingPacketArena2D
    where T : struct, IShaderArguments
{
    private readonly DrawingBufferArena2D<IGraphicsShaderDataBuffer<T>> _data = new(owner, (ulong)T.TransferSize, device.Caps.MaxBufferSize, Math.Max(device.Caps.StorageBufferOffsetAlignment, device.Caps.ArgumentTableBindingLimits.BufferRangeAlignment), capacity => device.CreateShaderDataBuffer<T>(artifact, capacity), compact ? null : typeof(T).Name, compact ? 4096UL : 65536UL);

    private readonly DrawingBufferArena2D<IGraphicsShaderDataBuffer<T>> _staging = new(owner, (ulong)T.TransferSize, device.Caps.MaxBufferSize, 1, capacity => device.CreateShaderDataBuffer<T>(artifact, capacity, MemoryPreference.Upload), preferredBytes: compact ? 4096UL : 65536UL);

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

    internal Range Rent(ulong count, Func<T[]> values, ulong capacity = 0)
    {
        DrawingBufferArena2D<IGraphicsShaderDataBuffer<T>>.Range storage = _data.Rent(Math.Max(count, capacity));
        try
        {
            var range = new Range(storage, _staging, Math.Max(count, capacity), owner, compact);
            range.Stage(0, count, values);
            return range;
        }
        catch
        {
            storage.Dispose();
            throw;
        }
    }

    internal sealed class Range(
        DrawingBufferArena2D<IGraphicsShaderDataBuffer<T>>.Range storage,
        DrawingBufferArena2D<IGraphicsShaderDataBuffer<T>> staging,
        ulong count,
        GraphicsRendererStorage budget,
        bool chargeTemporary) : DrawingPacketRange2D
    {
        private Func<T[]>? _values;
        private DrawingBufferArena2D<IGraphicsShaderDataBuffer<T>>.Range? _staging;
        private IDisposable? _temporary;
        private ulong _first;
        private ulong _length;

        internal ShaderDataSlice<T> Data => storage.Page.Buffer.SliceElements(storage.Offset, count);

        public override void Dispose()
        {
            storage.Dispose();
            ReleaseUpload();
        }

        // The table keeps the whole device range. A completed batch can populate a
        // disjoint set of new records without retransferring the existing records.
        internal void Stage(ulong first, ulong length, Func<T[]> source)
        {
            if (_staging is not null || first > count || length > count - first)
            {
                throw new InvalidOperationException("A packet upload is pending or exceeds the bound range.");
            }

            IDisposable? temporary = chargeTemporary ? budget.ReserveRecording(checked((long)length * T.TransferSize)) : null;
            try
            {
                _staging = staging.Rent(length);
                _temporary = temporary;
                _values = source;
                _first = first;
                _length = length;
                Resident = Recorded = false;
            }
            catch
            {
                temporary?.Dispose();
                throw;
            }
        }

        internal override async ValueTask UploadAsync(CancellationToken token)
        {
            IGraphicsShaderDataBuffer<T> upload = _staging!.Page.Buffer;
            if (!upload.IsMapped)
            {
                await upload.MapAsync(token).ConfigureAwait(false);
            }

            upload.CopyFrom(_values!(), _staging.Offset);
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
                GraphicsPipelineShaderDataBuffer<T> data = builder.GetOrImportShaderDataBuffer(storage.Page.Buffer, storage.Page.Initialized ? Read : default, "drawing2d.packet.data");
                pass.UseShaderDataCore(data, 0, data.Count, copy ? CopyWrite : Read, false, true, registerReference: false);
            }

            if (copy && declared.Add(_staging!.Page.Buffer))
            {
                GraphicsPipelineShaderDataBuffer<T> upload = builder.GetOrImportShaderDataBuffer(_staging.Page.Buffer, new(PipelineStage.Host | PipelineStage.Copy, ResourceAccess.HostWrite | ResourceAccess.CopyRead), "drawing2d.packet.upload");
                pass.UseShaderDataCore(upload, 0, upload.Count, CopyRead, false, true, registerReference: false);
            }
        }

        internal override void Copy(IGraphicsCommandBuffer commands)
        {
            commands.CopyBuffer(_staging!.Page.Buffer.SliceElements(_staging.Offset, _length), storage.Page.Buffer.SliceElements(storage.Offset + _first, _length));
            Recorded = true;
        }

        internal override void Complete()
        {
            if (Recorded)
            {
                Resident = true;
                storage.Page.Initialized = true;
                ReleaseUpload();
            }
        }

        private void ReleaseUpload()
        {
            _values = null;
            _staging?.Dispose();
            _staging = null;
            _temporary?.Dispose();
            _temporary = null;
        }
    }
}
