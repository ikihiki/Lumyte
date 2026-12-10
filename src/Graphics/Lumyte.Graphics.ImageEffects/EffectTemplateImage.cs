using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>A definition-local image schema, containing no native or graph-local execution handle.</summary>
/// <param name="Texture">The immutable texture symbol.</param>
/// <param name="Bounds">The specialized image bounds.</param>
/// <param name="ColorSemantic">The specialized linear interpretation.</param>
public readonly record struct EffectTemplateImage(GraphicsTemplateTexture Texture, EffectPixelRect Bounds, EffectColorSemantic ColorSemantic)
{
    /// <summary>Gets the typed producing stage value.</summary>
    public GraphicsValue<EffectStageData> Value { get; init; }

    /// <summary>Gets the exact logical image field in the producer's schema.</summary>
    public GraphicsResourceField<EffectStageData, Lumyte.Graphics.Abstractions.IGraphicsTexture>? Field { get; init; }

    /// <summary>Projects an image from a checked common stage result without evaluating it.</summary>
    /// <param name="value">The common stage result.</param>
    /// <param name="field">The producer's declared logical image field.</param>
    /// <param name="bounds">The fixed image bounds.</param>
    /// <param name="semantic">The image interpretation.</param>
    /// <returns>The immutable effect image schema.</returns>
    public static EffectTemplateImage FromStage(GraphicsValue<EffectStageData> value, GraphicsResourceField<EffectStageData, Lumyte.Graphics.Abstractions.IGraphicsTexture> field, EffectPixelRect bounds, EffectColorSemantic semantic)
    {
        GraphicsResourceValue<Lumyte.Graphics.Abstractions.IGraphicsTexture> resource = value.Resource(field);
        return new((GraphicsTemplateTexture)resource.Resource!.Symbol, bounds, semantic) { Value = value, Field = field };
    }
}
