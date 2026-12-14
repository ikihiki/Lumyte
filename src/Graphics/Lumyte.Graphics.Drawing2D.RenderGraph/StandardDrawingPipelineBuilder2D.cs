using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Configures the standard raster drawing component policy without drawing commands.</summary>
public sealed class StandardDrawingPipelineBuilder2D
{
    /// <summary>Builds an immutable policy host accepting fresh commands at every admission.</summary>
    /// <param name="session">The mandatory owner of retained renderer storage.</param>
    /// <returns>The common renderer.</returns>
    public DrawingRenderer2D Build(GraphicsPipelineSession session) => new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.Standard).Build(session);
}
