using Lumyte.Graphics.Abstractions;

namespace Lumyte.Tests.Graphics;

internal sealed class CpuComputePipeline(Fake3D owner, ComputePipelineDesc desc) : CpuResource(owner), IGraphicsComputePipeline
{
    public ComputePipelineDesc Desc => desc;
}
