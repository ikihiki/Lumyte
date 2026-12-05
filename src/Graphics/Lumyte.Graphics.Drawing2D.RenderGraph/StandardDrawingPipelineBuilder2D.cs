using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Configures the standard raster drawing component policy without drawing commands.</summary>
public sealed class StandardDrawingPipelineBuilder2D
{
    /// <summary>Builds an immutable policy host accepting fresh commands at every admission.</summary>
    /// <param name="capabilities">The device capability schema.</param>
    /// <returns>The common renderer.</returns>
    public DrawingRenderer2D Build(DeviceCaps capabilities) => new DrawingPipelineBuilder2D().Build(capabilities);
}
