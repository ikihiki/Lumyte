using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.ImageEffects.Tests;

internal static class EffectStageFixture
{
    internal static EffectTemplateImage Generate(EffectTemplateContext context, GraphicsPipelineTemplateBuilder builder, TextureDesc description, EffectPixelRect bounds, EffectColorSemantic semantic)
    {
        EffectTemplateImage image = context.AllocateImage(builder, description, bounds, semantic);
        GraphicsResourceField<EffectStageData, IGraphicsTexture> field = image.Field!;
        var contract = new GraphicsStageContract<EffectStageData, EffectStageData>(image.Value.Shape, image.Value.Shape, [new(field, GraphicsResourceSource.Field(field))], [new(field, GraphicsAccessKind.Write, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), new(new TextureViewDesc { MipLevelCount = 1, ArrayLayerCount = 1 }), discard: true)], GraphicsStageEffects.None);
        GraphicsValue<EffectStageData> output = builder.Stage("generate", image.Value, new GraphicsRecordingStage<EffectStageData, EffectStageData>(contract, (_, data) => data));
        return EffectTemplateImage.FromStage(output, field, bounds, semantic);
    }
}
