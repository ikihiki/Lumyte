using Lumyte.Graphics.ImageEffects;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Describes finite layer contents and post-composition effects.</summary>
public sealed record LayerOptions2D
{
    /// <summary>Gets the local input clip captured at BeginLayer.</summary>
    public required Rect2D ContentBounds { get; init; }

    /// <summary>Gets the effect subgraph callback applied to the completed layer.</summary>
    public Func<ImageEffectSubgraph, EffectImage>? Effects { get; init; }

    /// <summary>Gets the reusable effect declaration for template mode; mutually exclusive with Effects.</summary>
    public ImageEffectPipeline? PipelineEffects { get; init; }

    /// <summary>Gets the finite opacity applied once after effects.</summary>
    public float Opacity { get; init; } = 1;

    /// <summary>Gets premultiplied-linear whole-layer compositing; nondefault modes require a Sampled parent target.</summary>
    public CompositeMode2D BlendMode { get; init; } = CompositeMode2D.SrcOver;

    /// <summary>Gets the optional local clip applied only to the effect output.</summary>
    public Rect2D? OutputClip { get; init; }
}
