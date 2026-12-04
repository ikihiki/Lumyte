using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>Provides immutable host-ready specialization data to effect template authors.</summary>
/// <param name="colorSemantic">The specialized input interpretation.</param>
/// <param name="shaders">The typed per-invocation shader provider parameter.</param>
public sealed class EffectTemplateContext(EffectColorSemantic colorSemantic, GraphicsTemplateParameter<ImageEffectShaders?> shaders)
{
    /// <summary>Gets the specialized image interpretation.</summary>
    public EffectColorSemantic ColorSemantic { get; } = colorSemantic;

    /// <summary>Gets the parameter identity; its borrowed shader value is supplied only at invocation.</summary>
    public GraphicsTemplateParameter<ImageEffectShaders?> Shaders { get; } = shaders;

    /// <summary>Declares fresh instance preparation without running it during specialization.</summary>
    /// <param name="builder">The template receiving the preparation stage.</param>
    /// <param name="initialize">The borrowed immutable recipe operating on a fresh resource owner.</param>
    public void Prepare(GraphicsPipelineTemplateBuilder builder, Action<EffectPreparationContext> initialize)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(initialize);
        builder.AddPass(
            "effect-preparation",
            preparation =>
            {
                var owner = new EffectPreparationContext(preparation.Device, ColorSemantic, preparation.Parameter(Shaders));
                preparation.Own(owner);
                initialize(owner);
                return owner;
            },
            (_, _) => { }).KeepAlive();
    }

    internal EffectTemplateContext WithColorSemantic(EffectColorSemantic semantic) => new(semantic, Shaders);
}
