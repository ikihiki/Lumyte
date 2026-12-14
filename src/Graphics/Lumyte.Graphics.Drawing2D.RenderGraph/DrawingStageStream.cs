using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingStageStream<T>(int upload, int data, ulong count, Func<DrawingStageRun, T[]> values) : IDrawingStageStream
    where T : struct, IShaderArguments
{
    public int Upload { get; } = upload;

    public int Data { get; } = data;

    public void Resolve(GraphicsCpuStageContext context, DrawingStageRun run)
        => run.References[Data] = context.ShaderDataReference(run.Value<GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>>(Data), 0, count);

    public GraphicsReferenceRequirement Reference<TPayload>(GraphicsResourceField field)
        => GraphicsReferenceRequirement.ShaderData((GraphicsResourceField<TPayload, IGraphicsShaderDataBuffer<T>>)field, 0, count);

    public ValueTask PackAsync(GraphicsCpuStageContext context, DrawingStageRun run, CancellationToken token)
        => context.WriteShaderDataUploadAsync<T>(run.Value<GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>>(Upload), 0, values(run), token);

    public void Copy(GraphicsRecordingStageContext context, DrawingStageRun run)
        => context.Commands.CopyBuffer(context.Resolve(run.Value<GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>>(Upload)).SliceElements(0, count), context.Resolve(run.Value<GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>>(Data)).SliceElements(0, count));
}
