using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Borrows one frame image with its explicit initial synchronization state.</summary>
/// <param name="Texture">The native image retained by the caller through GPU completion.</param>
/// <param name="InitialState">The image state before this invocation.</param>
/// <param name="InitialScope">The previous external access scope.</param>
public readonly record struct DrawingTextureInput2D(IGraphicsTexture Texture, TextureState InitialState, BarrierScope InitialScope)
{
    internal DrawingTextureInput2D(GraphicsPipelineTexture linked)
        : this(null!, linked.InitialState, linked.InitialScope)
    {
        Linked = linked;
    }

    internal GraphicsPipelineTexture? Linked { get; }
}
