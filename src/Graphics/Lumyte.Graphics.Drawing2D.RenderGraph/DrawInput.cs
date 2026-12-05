using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Contains this invocation's logical image inputs and borrowed CPU services.</summary>
public sealed class DrawInput
{
    internal DrawInput(GraphicsResourceValue<IGraphicsTexture> target, GraphicsResourceValue<IGraphicsTexture>[] images, DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders, DrawingRecordCompilation2D definition)
    {
        Target = target;
        Images = Array.AsReadOnly(images);
        Resources = resources;
        EffectShaders = effectShaders;
        Definition = definition;
    }

    /// <summary>Gets the logical drawing destination, not a native allocation.</summary>
    internal GraphicsResourceValue<IGraphicsTexture> Target { get; }

    /// <summary>Gets logical sampled images in fixed schema order.</summary>
    internal IReadOnlyList<GraphicsResourceValue<IGraphicsTexture>> Images { get; }

    /// <summary>Gets the borrowed native drawing service.</summary>
    internal DrawingPipelineResources2D Resources { get; }

    /// <summary>Gets the borrowed optional effect shader service.</summary>
    internal ImageEffectShaders? EffectShaders { get; }

    internal DrawingRecordCompilation2D Definition { get; }
}
