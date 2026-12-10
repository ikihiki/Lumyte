namespace Lumyte.Graphics.Pipelines;

internal sealed class GraphicsLogicalResource(object owner, GraphicsResourceDescriptor descriptor, object symbol, bool allocated = false)
{
    internal object Owner { get; } = owner;

    internal GraphicsResourceDescriptor Descriptor { get; } = descriptor;

    internal object Symbol { get; } = symbol;

    internal bool IsAllocation { get; } = allocated;

    internal GraphicsTemplatePass? Producer { get; set; }
}
