using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Verifies graph compilation and synchronization without a GPU or native bindings.</summary>
public sealed partial class RenderGraphTests
{
    private static BarrierScope ColorWrite => new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);

    private static BarrierScope CopyWrite => new(PipelineStage.Copy, ResourceAccess.CopyWrite);

    private static BarrierScope CopyRead => new(PipelineStage.Copy, ResourceAccess.CopyRead);

    private static BarrierScope FragmentRead => new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);

    private static BarrierScope ComputeRead => new(PipelineStage.ComputeShader, ResourceAccess.ShaderRead);
}
