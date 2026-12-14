using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks culling, temporary lifetime, exports and shader data integration.</summary>
public sealed partial class PracticalRenderGraphTests
{
    private static BarrierScope CopyWrite => new(PipelineStage.Copy, ResourceAccess.CopyWrite);

    private static BarrierScope CopyRead => new(PipelineStage.Copy, ResourceAccess.CopyRead);

    private static BarrierScope ShaderRead => new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
}
