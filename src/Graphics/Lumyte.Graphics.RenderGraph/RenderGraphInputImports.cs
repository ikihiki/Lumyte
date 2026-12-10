using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Admits native inputs through ordinary adapter input stages and typed template invocation.</summary>
public static partial class RenderGraphInputImports
{
    /// <summary>Imports a texture through a stage-local acquisition contract, never a runtime argument map.</summary>
    /// <param name="builder">The receiving common execution plan builder.</param>
    /// <param name="texture">The borrowed native allocation.</param>
    /// <param name="state">The actual preceding image state.</param>
    /// <param name="scope">The preceding synchronization scope.</param>
    /// <param name="name">The static diagnostic input name.</param>
    /// <returns>The admitted graph-local identity.</returns>
    public static GraphicsPipelineTexture Texture(GraphicsPipelineBuilder builder, IGraphicsTexture texture, TextureState state, BarrierScope scope, string name = "texture-input")
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(texture);
        var graph = new RenderGraphTemplateBuilder();
        var descriptor = GraphicsResourceDescriptor.Texture(new() { Width = texture.Width, Height = texture.Height, MipLevels = texture.MipLevels, ArrayLayers = texture.ArrayLayers, Format = texture.Format, Usage = texture.Usage });
        GraphicsTemplateTexture symbol = graph.InputTexture((TextureDesc)descriptor.Recipe, name);
        var native = new GraphicsNativeResourceField<(IGraphicsTexture Allocation, TextureState State, BarrierScope Scope), IGraphicsTexture>(name, descriptor, frame => frame.Allocation, frame => new(frame.State, frame.Scope));
        GraphicsResourceField<GraphicsResourceValue<IGraphicsTexture>, IGraphicsTexture> field = graph.TextureField<GraphicsResourceValue<IGraphicsTexture>>(symbol, logical => logical);
        var contract = new GraphicsStageContract<(IGraphicsTexture Allocation, TextureState State, BarrierScope Scope), GraphicsResourceValue<IGraphicsTexture>>(new([native]), new([field]), [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => projection.Resource(native));
        using GraphicsPipelineTemplate<(IGraphicsTexture Allocation, TextureState State, BarrierScope Scope), RenderGraphOutput> template = graph.Compile(new GraphicsInputStage<(IGraphicsTexture Allocation, TextureState State, BarrierScope Scope), GraphicsResourceValue<IGraphicsTexture>>(contract));
        GraphicsPipelineTemplateInstance instance = builder.Invoke(template, (texture, state, scope), GraphicsOutputSelection.None);
        return instance.Texture(symbol);
    }

    /// <summary>Imports a buffer through a stage-local acquisition contract, never a runtime argument map.</summary>
    /// <typeparam name="T">The declared element type.</typeparam>
    /// <param name="builder">The receiving common execution plan builder.</param>
    /// <param name="buffer">The borrowed native allocation.</param>
    /// <param name="scope">The preceding synchronization scope.</param>
    /// <param name="name">The static diagnostic input name.</param>
    /// <returns>The admitted graph-local identity.</returns>
    public static GraphicsPipelineBuffer<T> Buffer<T>(GraphicsPipelineBuilder builder, IGraphicsBuffer<T> buffer, BarrierScope scope, string name = "buffer-input")
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(buffer);
        var graph = new RenderGraphTemplateBuilder();
        var descriptor = GraphicsResourceDescriptor.Buffer(new BufferDesc<T> { Count = buffer.Count, Usage = buffer.Usage, Memory = buffer.Memory });
        GraphicsTemplateBuffer<T> symbol = graph.InputBuffer((BufferDesc<T>)descriptor.Recipe, name);
        var native = new GraphicsNativeResourceField<(IGraphicsBuffer<T> Allocation, BarrierScope Scope), IGraphicsBuffer<T>>(name, descriptor, frame => frame.Allocation, frame => new(TextureState.Undefined, frame.Scope));
        GraphicsResourceField<GraphicsResourceValue<IGraphicsBuffer<T>>, IGraphicsBuffer<T>> field = graph.BufferField<GraphicsResourceValue<IGraphicsBuffer<T>>, T>(symbol, logical => logical);
        var contract = new GraphicsStageContract<(IGraphicsBuffer<T> Allocation, BarrierScope Scope), GraphicsResourceValue<IGraphicsBuffer<T>>>(new([native]), new([field]), [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => projection.Resource(native));
        using GraphicsPipelineTemplate<(IGraphicsBuffer<T> Allocation, BarrierScope Scope), RenderGraphOutput> template = graph.Compile(new GraphicsInputStage<(IGraphicsBuffer<T> Allocation, BarrierScope Scope), GraphicsResourceValue<IGraphicsBuffer<T>>>(contract));
        GraphicsPipelineTemplateInstance instance = builder.Invoke(template, (buffer, scope), GraphicsOutputSelection.None);
        return instance.Buffer(symbol);
    }

    /// <summary>Imports a shaderdata through a stage-local acquisition contract, never a runtime argument map.</summary>
    /// <typeparam name="T">The declared element type.</typeparam>
    /// <param name="builder">The receiving common execution plan builder.</param>
    /// <param name="buffer">The borrowed native allocation.</param>
    /// <param name="artifact">The exact shader-data ABI artifact.</param>
    /// <param name="scope">The preceding synchronization scope.</param>
    /// <param name="name">The static diagnostic input name.</param>
    /// <returns>The admitted graph-local identity.</returns>
    public static GraphicsPipelineShaderDataBuffer<T> ShaderData<T>(GraphicsPipelineBuilder builder, IGraphicsShaderDataBuffer<T> buffer, ShaderArtifact artifact, BarrierScope scope, string name = "shader-data-input")
        where T : struct, IShaderArguments
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(buffer);
        var graph = new RenderGraphTemplateBuilder();
        var descriptor = GraphicsResourceDescriptor.ShaderData<T>(artifact, buffer.Count, buffer.Memory);
        GraphicsTemplateShaderDataBuffer<T> symbol = graph.ShaderDataBuffer<T>(artifact, buffer.Count, name, input: true, memory: buffer.Memory);
        var native = new GraphicsNativeResourceField<(IGraphicsShaderDataBuffer<T> Allocation, BarrierScope Scope), IGraphicsShaderDataBuffer<T>>(name, descriptor, frame => frame.Allocation, frame => new(TextureState.Undefined, frame.Scope));
        GraphicsResourceField<GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>, IGraphicsShaderDataBuffer<T>> field = graph.ShaderDataField<GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>, T>(symbol, logical => logical);
        var contract = new GraphicsStageContract<(IGraphicsShaderDataBuffer<T> Allocation, BarrierScope Scope), GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>>(new([native]), new([field]), [new(field, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => projection.Resource(native));
        using GraphicsPipelineTemplate<(IGraphicsShaderDataBuffer<T> Allocation, BarrierScope Scope), RenderGraphOutput> template = graph.Compile(new GraphicsInputStage<(IGraphicsShaderDataBuffer<T> Allocation, BarrierScope Scope), GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>>(contract));
        GraphicsPipelineTemplateInstance instance = builder.Invoke(template, (buffer, scope), GraphicsOutputSelection.None);
        return instance.ShaderDataBuffer(symbol);
    }
}
