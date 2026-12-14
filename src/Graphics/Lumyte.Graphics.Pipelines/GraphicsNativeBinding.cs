namespace Lumyte.Graphics.Pipelines;

internal sealed class GraphicsNativeBinding(GraphicsPipelineBuilder builder, GraphicsTemplateArguments arguments)
{
    internal GraphicsPipelineBuilder Builder { get; } = builder;

    internal GraphicsTemplateArguments Arguments { get; } = arguments;

    internal Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> Textures { get; } = [];
}
