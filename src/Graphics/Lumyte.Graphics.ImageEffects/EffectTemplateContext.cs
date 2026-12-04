using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>Provides immutable specialization data and a typed input-stage producer to effect authors.</summary>
/// <param name="colorSemantic">The specialized input interpretation.</param>
/// <param name="input">The common input-stage value carrying declared logical images and services.</param>
public sealed class EffectTemplateContext(EffectColorSemantic colorSemantic, GraphicsValue<EffectStageData> input)
{
    /// <summary>Gets the specialized image interpretation.</summary>
    public EffectColorSemantic ColorSemantic { get; } = colorSemantic;

    /// <summary>Gets the typed input-stage producer, with its immutable schema.</summary>
    public GraphicsValue<EffectStageData> Input { get; } = input;

    /// <summary>Declares fresh owned CPU preparation through a common stage contract.</summary>
    /// <param name="builder">The common typed author.</param>
    /// <param name="initialize">The immutable recipe operating on a fresh resource owner.</param>
    public void Prepare(GraphicsPipelineTemplateBuilder builder, Action<EffectPreparationContext> initialize)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(initialize);
        GraphicsResourceOrigin[] origins = Input.Shape.Fields.OfType<GraphicsResourceField>().Select(field => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(field))).ToArray();
        var contract = new GraphicsStageContract<EffectStageData, EffectStageData>(Input.Shape, Input.Shape, origins, [], GraphicsStageEffects.Observable);
        builder.Stage("effect-preparation", Input, new GraphicsCpuStage<EffectStageData, EffectStageData>(contract, (context, data) =>
        {
            var owner = new EffectPreparationContext(data.Device, ColorSemantic, data.Shaders);
            context.Own(owner);
            initialize(owner);
            return data;
        }));
    }

    /// <summary>Declares a logical temporary image through a typed allocation stage, without native allocation.</summary>
    /// <param name="builder">The common typed author.</param>
    /// <param name="description">The static image descriptor.</param>
    /// <param name="bounds">The fixed image bounds.</param>
    /// <param name="semantic">The image interpretation.</param>
    /// <returns>The typed image producer; its contents still require an actual recording stage.</returns>
    public EffectTemplateImage AllocateImage(GraphicsPipelineTemplateBuilder builder, TextureDesc description, EffectPixelRect bounds, EffectColorSemantic semantic)
    {
        ArgumentNullException.ThrowIfNull(description);
        if (bounds.IsEmpty || description.Width != bounds.Width || description.Height != bounds.Height || description.Format != TextureFormat.Rgba16Float || description.MipLevels != 1 || description.ArrayLayers != 1 || (description.Usage & TextureUsage.Sampled) == 0)
        {
            throw new InvalidOperationException("Effect output must be a sampled, single-mip/layer Rgba16Float image matching its bounds.");
        }

        var descriptor = GraphicsResourceDescriptor.Texture(description);
        var field = new GraphicsResourceField<EffectStageData, IGraphicsTexture>("image", descriptor, data => data.Images[0]);
        var shape = new GraphicsShape<EffectStageData>([field]);
        var contract = new GraphicsStageContract<EffectStageData, EffectStageData>(Input.Shape, shape, [new(field, GraphicsResourceSource.Allocation(descriptor))], [], GraphicsStageEffects.None);
        GraphicsValue<EffectStageData> value = builder.Stage("effect-image", Input, new GraphicsCpuStage<EffectStageData, EffectStageData>(contract, (context, data) => new(data.Device, data.Shaders, [context.Output(field)])));
        return EffectTemplateImage.FromStage(value, field, bounds, semantic);
    }

    internal EffectTemplateContext WithColorSemantic(EffectColorSemantic semantic) => new(semantic, Input);
}
