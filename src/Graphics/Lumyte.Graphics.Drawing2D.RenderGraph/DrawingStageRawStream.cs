using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingStageRawStream<T>(int upload, int data, T[] values) : IDrawingStageStream
    where T : unmanaged
{
    public int Upload { get; } = upload;

    public int Data { get; } = data;

    public void Resolve(GraphicsCpuStageContext context, DrawingStageRun run)
        => run.References[Data] = context.BufferReference(run.Value<GraphicsResourceValue<IGraphicsBuffer<T>>>(Data), 0, (ulong)values.Length);

    public GraphicsReferenceRequirement Reference<TPayload>(GraphicsResourceField field)
        => GraphicsReferenceRequirement.Buffer((GraphicsResourceField<TPayload, IGraphicsBuffer<T>>)field, 0, (ulong)values.Length);

    public ValueTask PackAsync(GraphicsCpuStageContext context, DrawingStageRun run, CancellationToken token)
        => context.WriteUploadAsync<T>(run.Value<GraphicsResourceValue<IGraphicsBuffer<T>>>(Upload), 0, values, token);

    public void Copy(GraphicsRecordingStageContext context, DrawingStageRun run)
        => context.Commands.CopyBuffer(context.Resolve(run.Value<GraphicsResourceValue<IGraphicsBuffer<T>>>(Upload)).SliceElements(0, (ulong)values.Length), context.Resolve(run.Value<GraphicsResourceValue<IGraphicsBuffer<T>>>(Data)).SliceElements(0, (ulong)values.Length));
}
