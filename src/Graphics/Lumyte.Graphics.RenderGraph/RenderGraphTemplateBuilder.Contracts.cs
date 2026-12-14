using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Associates adapter input symbols with typed contract fields.</summary>
internal sealed partial class RenderGraphTemplateBuilder
{
    private readonly Dictionary<GraphicsResourceField, object> _contractFields = [];

    /// <summary>Declares logical texture input field metadata, never acquiring native storage.</summary>
    /// <typeparam name="TInput">The logical payload type.</typeparam>
    /// <param name="texture">An input symbol owned by this adapter.</param>
    /// <param name="read">The logical field projection.</param>
    /// <returns>The typed schema field.</returns>
    public GraphicsResourceField<TInput, IGraphicsTexture> TextureField<TInput>(GraphicsTemplateTexture texture, Func<TInput, GraphicsResourceValue<IGraphicsTexture>> read)
    {
        _declarations.Check(texture);
        if (!texture.IsInput)
        {
            throw new ArgumentException("A contract field requires an input symbol.", nameof(texture));
        }

        var field = new GraphicsResourceField<TInput, IGraphicsTexture>(texture.Name, GraphicsResourceDescriptor.Texture(texture.Description), read);
        _contractFields.Add(field, texture);
        return field;
    }

    /// <summary>Declares typed raw buffer input field metadata.</summary>
    /// <typeparam name="TInput">The payload type.</typeparam>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="buffer">An input symbol owned by this adapter.</param>
    /// <param name="read">The logical projection.</param>
    /// <returns>The typed schema field.</returns>
    public GraphicsResourceField<TInput, IGraphicsBuffer<T>> BufferField<TInput, T>(GraphicsTemplateBuffer<T> buffer, Func<TInput, GraphicsResourceValue<IGraphicsBuffer<T>>> read)
        where T : unmanaged
    {
        _declarations.Check(buffer);
        if (!buffer.IsInput)
        {
            throw new ArgumentException("A contract field requires an input symbol.", nameof(buffer));
        }

        var field = new GraphicsResourceField<TInput, IGraphicsBuffer<T>>(buffer.Name, GraphicsResourceDescriptor.Buffer(buffer.Description), read);
        _contractFields.Add(field, buffer);
        return field;
    }

    /// <summary>Declares generated shader-data input field metadata.</summary>
    /// <typeparam name="TInput">The payload type.</typeparam>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="buffer">An input symbol owned by this adapter.</param>
    /// <param name="read">The logical projection.</param>
    /// <returns>The typed schema field.</returns>
    public GraphicsResourceField<TInput, IGraphicsShaderDataBuffer<T>> ShaderDataField<TInput, T>(GraphicsTemplateShaderDataBuffer<T> buffer, Func<TInput, GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>> read)
        where T : struct, IShaderArguments
    {
        _declarations.Check(buffer);
        if (!buffer.IsInput)
        {
            throw new ArgumentException("A contract field requires an input symbol.", nameof(buffer));
        }

        var field = new GraphicsResourceField<TInput, IGraphicsShaderDataBuffer<T>>(buffer.Name, GraphicsResourceDescriptor.ShaderData<T>(buffer.Artifact, buffer.Count, buffer.Memory), read);
        _contractFields.Add(field, buffer);
        return field;
    }

    /// <summary>Freezes the complete adapter declaration with a mandatory typed root contract.</summary>
    /// <typeparam name="TFrame">The invocation frame type.</typeparam>
    /// <typeparam name="TInput">The logical input payload type.</typeparam>
    /// <param name="inputStage">The input stage owning complete one-to-one acquisition.</param>
    /// <returns>A normal typed graphics template.</returns>
    public GraphicsPipelineTemplate<TFrame, RenderGraphOutput> Compile<TFrame, TInput>(GraphicsInputStage<TFrame, TInput> inputStage)
    {
        ArgumentNullException.ThrowIfNull(inputStage);
        GraphicsTemplateParameter<GraphicsInvocationState> parameter = _declarations.Parameter<GraphicsInvocationState>();
        GraphicsPipelineTemplate snapshot = _declarations.Compile();
        var declaration = new GraphicsAdapterDeclaration<TInput, RenderGraphOutput>(snapshot, parameter, _contractFields);
        return GraphicsAdapterLowering.Compile<TFrame, TInput, RenderGraphOutput>(declaration, inputStage);
    }
}
