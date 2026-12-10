using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal abstract record DrawingLayerNode
{
    internal sealed record Segment(DrawingRecordCompilation2D Definition, int FirstTexture, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>>? Compose = null) : DrawingLayerNode;

    internal sealed record Layer(EffectPixelRect Bounds, DrawingTargetInfo2D Geometry, DrawingState2D State, LayerOptions2D Options, DrawingLayerNode[] Children) : DrawingLayerNode;

    internal sealed record Backdrop(DrawingState2D State, BackdropEffectOptions2D Options) : DrawingLayerNode;
}
