using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

internal static class RenderGraphEngineDeclarations
{
    internal static void UseBuffer<T>(GraphicsPipelinePass pass, GraphicsPipelineBuffer<T> buffer, BarrierScope scope)
        where T : unmanaged => pass.UseBuffer(buffer, scope);
}
