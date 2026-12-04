using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingTemplateStream2D<T>
    where T : struct, IShaderArguments
{
    private readonly Func<GraphicsTemplatePreparationContext, T[]> _values;

    internal DrawingTemplateStream2D(GraphicsPipelineTemplateBuilder builder, ShaderArtifact artifact, ulong count, string name, Func<GraphicsTemplatePreparationContext, T[]> values)
    {
        Upload = builder.ShaderDataBuffer<T>(artifact, count, name + ".upload", memory: MemoryPreference.Upload);
        Data = builder.ShaderDataBuffer<T>(artifact, count, name + ".data");
        _values = values;
    }

    internal GraphicsTemplateShaderDataBuffer<T> Upload { get; }

    internal GraphicsTemplateShaderDataBuffer<T> Data { get; }

    internal async ValueTask PackAsync(GraphicsTemplatePreparationContext producer, GraphicsTemplatePreparationContext consumer, CancellationToken token)
    {
        IGraphicsShaderDataBuffer<T> upload = producer.GetUploadShaderDataBuffer(Upload);
        try
        {
            await upload.MapAsync(token).ConfigureAwait(false);
            upload.CopyFrom(_values(consumer));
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
        initialize.UseShaderDataBuffer(Upload, new(PipelineStage.Host, ResourceAccess.HostWrite), discard: true);
        transfer.UseShaderDataBuffer(Upload, new(PipelineStage.Copy, ResourceAccess.CopyRead));
        transfer.UseShaderDataBuffer(Data, new(PipelineStage.Copy, ResourceAccess.CopyWrite), discard: true);
        draw.UseShaderDataBuffer(Data, new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
    }

    internal void Copy(GraphicsTemplateContext context)
        => context.Context.Commands.CopyBuffer(context.Context.GetShaderDataBuffer(context.ShaderDataBuffer(Upload)).SliceElements(0, Upload.Count), context.Context.GetShaderDataBuffer(context.ShaderDataBuffer(Data)).SliceElements(0, Data.Count));
}
