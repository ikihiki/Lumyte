using Lumyte.Graphics.Abstractions;

namespace Lumyte.Tests.Graphics;

internal sealed class CpuPipeline(Fake3D owner, GraphicsPipelineDesc desc) : CpuResource(owner), IGraphicsPipeline
{
    public GraphicsPipelineDesc Desc => desc;
}
