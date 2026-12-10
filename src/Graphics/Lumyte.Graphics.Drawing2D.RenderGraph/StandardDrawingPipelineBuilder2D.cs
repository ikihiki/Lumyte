using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Configures the standard raster drawing component policy without drawing commands.</summary>
public sealed class StandardDrawingPipelineBuilder2D
{
    /// <summary>Gets the raster components used by the common renderer.</summary>
    public DrawingRasterization2D Rasterization { get; init; }

    /// <summary>Builds an immutable policy host accepting fresh commands at every admission.</summary>
    /// <param name="session">The mandatory owner of retained renderer storage.</param>
    /// <returns>The common renderer.</returns>
    public DrawingRenderer2D Build(GraphicsPipelineSession session)
    {
        if (!Enum.IsDefined(Rasterization))
        {
            throw new ArgumentOutOfRangeException(nameof(Rasterization));
        }

        DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Build(session);
        renderer.Rasterization = Rasterization;
        return renderer;
    }
}
