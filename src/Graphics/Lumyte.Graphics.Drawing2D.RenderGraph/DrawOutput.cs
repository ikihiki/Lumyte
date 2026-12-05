using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Identifies the declared logical image produced by an ordered drawing component.</summary>
/// <param name="target">The contract-declared logical destination, never a native allocation.</param>
public sealed class DrawOutput(GraphicsResourceValue<IGraphicsTexture> target)
{
    /// <summary>Gets the logical destination used by the component output contract.</summary>
    public GraphicsResourceValue<IGraphicsTexture> Target { get; } = target;
}
