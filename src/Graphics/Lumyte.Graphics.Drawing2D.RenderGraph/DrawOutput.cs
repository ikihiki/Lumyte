using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Identifies the declared logical image produced by an ordered drawing component.</summary>
public sealed class DrawOutput
{
    internal DrawOutput(GraphicsResourceValue<IGraphicsTexture> target)
    {
        Target = target;
    }

    internal GraphicsResourceValue<IGraphicsTexture> Target { get; }
}
