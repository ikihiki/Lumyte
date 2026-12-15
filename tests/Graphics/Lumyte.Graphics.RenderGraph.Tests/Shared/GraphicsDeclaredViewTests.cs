using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises finite static view recipes before native allocation and during scoped recording.</summary>
public sealed partial class GraphicsDeclaredViewTests
{
    private static GraphicsPipelineTemplate<int, Image> Build(int views, Action<GraphicsRecordingStageContext, Image>? record)
    {
        var descriptor = GraphicsResourceDescriptor.Texture(new() { Width = 4, Height = 4, ArrayLayers = 2049, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment });
        var field = new GraphicsResourceField<Image, IGraphicsTexture>("image", descriptor, image => image.Texture);
        var shape = new GraphicsShape<Image>([field]);
        var cpu = new GraphicsShape<int>([]);
        var input = new GraphicsInputStage<int, int>(new(cpu, cpu, [], [], GraphicsStageEffects.None, inputProjection: _ => 0));
        var allocation = new GraphicsStageContract<int, Image>(cpu, shape, [new(field, GraphicsResourceSource.Allocation(descriptor))], [], GraphicsStageEffects.None);
        GraphicsResourceAccess[] accesses = Enumerable.Range(0, views).Select(layer => new GraphicsResourceAccess(field, GraphicsAccessKind.Write, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), new(new TextureViewDesc { BaseArrayLayer = checked((uint)layer), ArrayLayerCount = 1, MipLevelCount = 1 }), discard: true)).ToArray();
        var recording = new GraphicsStageContract<Image, Image>(shape, shape, [new(field, GraphicsResourceSource.Field(field))], accesses, GraphicsStageEffects.None);
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<int> source = author.Input(input);
        GraphicsValue<Image> image = author.Stage("allocate-image", source, new GraphicsCpuStage<int, Image>(allocation, (context, _) => new(context.Output(field))));
        GraphicsValue<Image> result = author.Stage("record-image", image, new GraphicsRecordingStage<Image, Image>(recording, (context, value) =>
        {
            record?.Invoke(context, value);
            return value;
        }));
        return author.Compile<int, Image>(result);
    }

    private sealed record Image(GraphicsResourceValue<IGraphicsTexture> Texture);
}
