using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks partial updates and synchronization across independently compiled graphs.</summary>
public sealed partial class ReviewRegressionTests
{
    private static BarrierScope CopyRead => new(PipelineStage.Copy, ResourceAccess.CopyRead);

    private static BarrierScope CopyWrite => new(PipelineStage.Copy, ResourceAccess.CopyWrite);

    private static BarrierScope FragmentRead => new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);

    private static BarrierScope ComputeRead => new(PipelineStage.ComputeShader, ResourceAccess.ShaderRead);
}
