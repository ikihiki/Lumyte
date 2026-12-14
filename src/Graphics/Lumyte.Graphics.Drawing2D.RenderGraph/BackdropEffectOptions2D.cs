using Lumyte.Graphics.ImageEffects;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Describes an effect on the current layer contents preceding this command.</summary>
public sealed record BackdropEffectOptions2D
{
    /// <summary>Gets the local rectangle where the effected background replaces the original.</summary>
    public required Rect2D OutputBounds { get; init; }

    /// <summary>Gets the effect subgraph callback evaluated against the preceding background snapshot.</summary>
    public Func<ImageEffectSubgraph, EffectImage>? Effects { get; init; }

    /// <summary>Gets the reusable single-source effect declaration for template mode; mutually exclusive with Effects.</summary>
    public ImageEffectPipeline? PipelineEffects { get; init; }
}
