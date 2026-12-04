using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingTemplateRawStream2D<T>
    where T : unmanaged
{
    private readonly T[] _values;

    internal DrawingTemplateRawStream2D(GraphicsPipelineTemplateBuilder builder, T[] values, string name)
    {
        _values = values;
        Upload = builder.CreateBuffer(new BufferDesc<T> { Count = (ulong)values.Length, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload }, name + ".upload");
        Data = builder.CreateBuffer(new BufferDesc<T> { Count = (ulong)values.Length, Usage = BufferUsage.CopyDestination | BufferUsage.ShaderRead }, name + ".data");
    }

    internal GraphicsTemplateBuffer<T> Upload { get; }

    internal GraphicsTemplateBuffer<T> Data { get; }

    internal async ValueTask PackAsync(GraphicsTemplatePreparationContext context, CancellationToken token)
    {
        IGraphicsBuffer<T> upload = context.GetUploadBuffer(Upload);
        try
        {
            await upload.MapAsync(token).ConfigureAwait(false);
            upload.CopyFrom(_values);
        }
        finally
        {
            if (upload.IsMapped)
            {
                upload.Unmap();
            }
        }
    }

    internal void Declare(GraphicsTemplatePass initialize, GraphicsTemplatePass transfer, GraphicsTemplatePass draw)
    {
        initialize.UseBuffer(Upload, new(PipelineStage.Host, ResourceAccess.HostWrite), discard: true);
        transfer.UseBuffer(Upload, new(PipelineStage.Copy, ResourceAccess.CopyRead));
        transfer.UseBuffer(Data, new(PipelineStage.Copy, ResourceAccess.CopyWrite), discard: true);
        draw.UseBuffer(Data, new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
    }

    internal void Copy(GraphicsTemplateContext context)
        => context.Context.Commands.CopyBuffer(context.Context.GetBuffer(context.Buffer(Upload)).SliceElements(0, Upload.Count), context.Context.GetBuffer(context.Buffer(Data)).SliceElements(0, Data.Count));
}
