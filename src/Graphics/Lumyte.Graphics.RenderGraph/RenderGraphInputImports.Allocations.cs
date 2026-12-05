using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Provides fixed adapter allocation/export recipes through ordinary common stages.</summary>
public static partial class RenderGraphInputImports
{
    /// <summary>Declares one temporary image through an allocation-contract stage without native allocation.</summary>
    /// <param name="builder">The receiving execution builder.</param>
    /// <param name="description">The immutable allocation descriptor.</param>
    /// <param name="name">The static diagnostic resource name.</param>
    /// <returns>The admitted graph-local identity.</returns>
    public static GraphicsPipelineTexture CreateTexture(GraphicsPipelineBuilder builder, TextureDesc description, string name = "texture")
    {
        ArgumentNullException.ThrowIfNull(builder);
        var author = new GraphicsPipelineTemplateBuilder();
        var cpu = new GraphicsShape<int>([]);
        var input = new GraphicsInputStage<int, int>(new(cpu, cpu, [], [], GraphicsStageEffects.None, inputProjection: _ => 0));
        GraphicsValue<int> root = author.Input(input);
        var descriptor = GraphicsResourceDescriptor.Texture(description);
        var field = new GraphicsResourceField<GraphicsResourceValue<IGraphicsTexture>, IGraphicsTexture>(name, descriptor, value => value);
        var allocation = new GraphicsStageContract<int, GraphicsResourceValue<IGraphicsTexture>>(cpu, new([field]), [new(field, GraphicsResourceSource.Allocation(descriptor))], [], GraphicsStageEffects.None);
        GraphicsValue<GraphicsResourceValue<IGraphicsTexture>> value = author.Stage("allocate-image", root, new GraphicsCpuStage<int, GraphicsResourceValue<IGraphicsTexture>>(allocation, (context, _) => context.Output(field)));
        var symbol = (GraphicsTemplateTexture)value.Resource(field).Resource!.Symbol;
        using GraphicsPipelineTemplate<int, GraphicsResourceValue<IGraphicsTexture>> template = author.Compile<int, GraphicsResourceValue<IGraphicsTexture>>(value);
        return builder.Invoke(template, 0, GraphicsOutputSelection.None).Texture(symbol);
    }

    /// <summary>Declares a final state through a checked adapter input stage linked to this plan.</summary>
    /// <param name="builder">The receiving execution builder.</param>
    /// <param name="texture">The existing graph-local image identity.</param>
    /// <param name="state">The declared final external state.</param>
    /// <param name="scope">The final external accesses.</param>
    public static void ExportTexture(GraphicsPipelineBuilder builder, GraphicsPipelineTexture texture, TextureState state, BarrierScope scope)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(texture);
        var graph = new RenderGraphTemplateBuilder();
        var descriptor = GraphicsResourceDescriptor.Texture(texture.Description);
        GraphicsTemplateTexture symbol = graph.InputTexture(texture.Description, "export-input");
        var linked = new GraphicsLinkedTextureField<GraphicsPipelineTexture>("export-input", descriptor, value => value);
        GraphicsResourceField<GraphicsResourceValue<IGraphicsTexture>, IGraphicsTexture> field = graph.TextureField<GraphicsResourceValue<IGraphicsTexture>>(symbol, value => value);
        var contract = new GraphicsStageContract<GraphicsPipelineTexture, GraphicsResourceValue<IGraphicsTexture>>(new([linked]), new([field]), [new(field, GraphicsResourceSource.Field(linked))], [], GraphicsStageEffects.None, inputProjection: projection => projection.Resource(linked));
        graph.ExportTexture(symbol, state, scope);
        using GraphicsPipelineTemplate<GraphicsPipelineTexture, RenderGraphOutput> template = graph.Compile(new GraphicsInputStage<GraphicsPipelineTexture, GraphicsResourceValue<IGraphicsTexture>>(contract));
        builder.Invoke(template, texture, GraphicsOutputSelection.None);
    }
}
