using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingPacketQuadIndices2D : DrawingPacketRange2D
{
    private static readonly BarrierScope _indexRead = new(PipelineStage.IndexInput, ResourceAccess.IndexRead);
    private IGraphicsBuffer<ushort>? _upload;

    internal DrawingPacketQuadIndices2D(IGraphicDevice device)
    {
        _upload = device.CreateBuffer<ushort>(new() { Count = 6, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        try
        {
            Data = device.CreateBuffer<ushort>(new() { Count = 6, Usage = BufferUsage.Index | BufferUsage.CopyDestination });
        }
        catch
        {
            _upload.Dispose();
            throw;
        }
    }

    internal IGraphicsBuffer<ushort> Data { get; }

    public override void Dispose()
    {
        Data.Dispose();
        _upload?.Dispose();
    }

    internal override async ValueTask UploadAsync(CancellationToken token)
    {
        await _upload!.MapAsync(token).ConfigureAwait(false);
        try
        {
            _upload.CopyFrom([0, 1, 2, 2, 1, 3]);
        }
        finally
        {
            _upload.Unmap();
        }
    }

    internal override void Declare(GraphicsPipelineBuilder builder, GraphicsPipelinePass pass, bool copy, HashSet<object> declared)
    {
        if (declared.Add(Data))
        {
            GraphicsPipelineBuffer<ushort> data = builder.GetOrImportBuffer(Data, Resident ? _indexRead : default, "drawing2d.packet.quad-indices");
            pass.UseBufferCore(data, 0, data.Count, copy ? CopyWrite : _indexRead, false, true, registerReference: false);
        }

        if (copy && declared.Add(_upload!))
        {
            GraphicsPipelineBuffer<ushort> upload = builder.GetOrImportBuffer(_upload!, HostWrite, "drawing2d.packet.quad-indices.upload");
            pass.UseBufferCore(upload, 0, upload.Count, CopyRead, false, true, registerReference: false);
        }
    }

    internal override void Copy(IGraphicsCommandBuffer commands)
    {
        commands.CopyBuffer(_upload!.SliceElements(0, 6), Data.SliceElements(0, 6));
        Recorded = true;
    }

    internal override void Complete()
    {
        if (Recorded)
        {
            Resident = true;
            _upload?.Dispose();
            _upload = null;
        }
    }
}
