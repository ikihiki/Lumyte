using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Describes this admission's borrowed native destination and drawing geometry.</summary>
public sealed record DrawingTarget2D : DrawingTargetInfo2D
{
    /// <summary>Gets the borrowed native destination and its initial synchronization state.</summary>
    public required DrawingTextureInput2D Image { get; init; }

    internal ScissorRect? TileScissor { get; init; }
}
