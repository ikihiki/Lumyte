using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>CPU-only coverage of graph argument preparation, declarations, and compiled ownership.</summary>
public sealed partial class GraphArgumentOwnershipTests
{
    private static BarrierScope ShaderRead => new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);

    private static BarrierScope CopyWrite => new(PipelineStage.Copy, ResourceAccess.CopyWrite);

    private sealed class ProbePreparation(Action<GraphicsPipelinePreparationContext> prepare) : IGraphicsPipelinePreparation
    {
        public void Validate()
        {
        }

        public void Prepare(GraphicsPipelinePreparationContext context) => prepare(context);

        public void Dispose()
        {
        }
    }
}
