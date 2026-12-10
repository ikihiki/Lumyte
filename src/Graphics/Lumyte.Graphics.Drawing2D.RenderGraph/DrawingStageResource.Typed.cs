using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingStageResource<TResource>(int index, string name, GraphicsResourceDescriptor<TResource> descriptor) : DrawingStageResource(index, name, descriptor)
    where TResource : class
{
    internal override GraphicsResourceField Field<T>(Func<T, DrawingStageRun> run)
        => new GraphicsResourceField<T, TResource>(Name, descriptor, value => run(value).Value<GraphicsResourceValue<TResource>>(Index));

    internal override DrawingStageResource Remap(int index, string name) => new DrawingStageResource<TResource>(index, name, descriptor);

    internal override GraphicsResourceSource Source<T>(GraphicsValue<T> input, GraphicsResourceField field)
        => GraphicsResourceSource.Logical(input.Resource((GraphicsResourceField<T, TResource>)field));

    internal override object Output<T>(GraphicsCpuStageContext context, GraphicsResourceField field)
        => context.Output((GraphicsResourceField<T, TResource>)field);
}
