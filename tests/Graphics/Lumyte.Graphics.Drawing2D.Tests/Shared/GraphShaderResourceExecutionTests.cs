using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Exercises logical graph operations with generated typed roots and native reference identities.</summary>
public sealed partial class GraphShaderResourceExecutionTests
{
    private static BarrierScope ShaderRead => new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead);

    private static BarrierScope ColorWrite => new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
}
