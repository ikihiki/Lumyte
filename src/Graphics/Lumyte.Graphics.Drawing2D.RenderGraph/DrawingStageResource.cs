using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal abstract class DrawingStageResource(int index, string name, GraphicsResourceDescriptor descriptor)
{
    internal int Index { get; } = index;

    internal string Name { get; } = name;

    internal GraphicsResourceDescriptor Descriptor { get; } = descriptor;

    internal abstract GraphicsResourceField Field<T>(Func<T, DrawingStageRun> run);

    internal abstract object Output<T>(GraphicsCpuStageContext context, GraphicsResourceField field);
}
