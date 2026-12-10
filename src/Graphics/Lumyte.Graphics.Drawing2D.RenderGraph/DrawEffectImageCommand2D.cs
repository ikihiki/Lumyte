using System.Numerics;
using Lumyte.Graphics.ImageEffects;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>The full, premultiplied logical-image draw supplied to renderer selection by AppendDrawing.</summary>
public sealed record DrawEffectImageCommand2D : DrawingCommand2D
{
    internal DrawEffectImageCommand2D(EffectImage image)
        : base(new DrawingState2D(Matrix3x2.Identity, ClipStack2D.Empty))
    {
        Image = image;
    }

    /// <summary>Gets the same-graph display-linear input with its device-pixel bounds.</summary>
    public EffectImage Image { get; }
}
