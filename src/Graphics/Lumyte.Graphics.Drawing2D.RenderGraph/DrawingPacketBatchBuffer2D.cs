using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

// A private cohort owns these buffers; ranges in the original packet arenas stay borrowed.
internal sealed class DrawingPacketBatchBuffer2D<T> : DrawingPacketRange2D
    where T : struct, IShaderArguments
{
    private readonly IGraphicsShaderDataBuffer<T> _upload;
    private readonly Action<IGraphicsShaderDataBuffer<T>> _write;
    private readonly Func<ulong>? _writtenCount;
    private bool _initialized;

    internal DrawingPacketBatchBuffer2D(IGraphicDevice device, ShaderArtifact artifact, ulong count, Action<IGraphicsShaderDataBuffer<T>> write, Func<ulong>? writtenCount = null)
    {
        _write = write;
        _writtenCount = writtenCount;
        _upload = device.CreateShaderDataBuffer<T>(artifact, count, MemoryPreference.Upload);
        try
        {
            Data = device.CreateShaderDataBuffer<T>(artifact, count);
        }
        catch
        {
            _upload.Dispose();
            throw;
        }
    }

    internal IGraphicsShaderDataBuffer<T> Data { get; }

    public override void Dispose()
    {
        Data.Dispose();
        _upload.Dispose();
    }

    internal override async ValueTask UploadAsync(CancellationToken token)
    {
        await _upload.MapAsync(token).ConfigureAwait(false);
        try
        {
            _write(_upload);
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
            GraphicsPipelineShaderDataBuffer<T> data = builder.GetOrImportShaderDataBuffer(Data, _initialized ? Read : default, "drawing2d.packet-batch.data");
            pass.UseShaderDataCore(data, 0, data.Count, copy ? CopyWrite : Read, false, true, registerReference: false);
        }

        if (copy && declared.Add(_upload))
        {
            GraphicsPipelineShaderDataBuffer<T> upload = builder.GetOrImportShaderDataBuffer(_upload, new(PipelineStage.Host | PipelineStage.Copy, ResourceAccess.HostWrite | ResourceAccess.CopyRead), "drawing2d.packet-batch.upload");
            pass.UseShaderDataCore(upload, 0, upload.Count, CopyRead, false, true, registerReference: false);
        }
    }

    internal override void Copy(IGraphicsCommandBuffer commands)
    {
        ulong count = _writtenCount?.Invoke() ?? Data.Count;
        commands.CopyBuffer(_upload.SliceElements(0, count), Data.SliceElements(0, count));
        Recorded = true;
    }

    internal override void Complete()
    {
        if (Recorded)
        {
            Resident = true;
            _initialized = true;
        }
    }
}
