using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Stores an immutable resource allocation and compatibility recipe.</summary>
public abstract class GraphicsResourceDescriptor
{
    private protected GraphicsResourceDescriptor()
    {
    }

    internal abstract object Recipe { get; }

    /// <summary>Copies a texture descriptor without allocating a native resource.</summary>
    /// <param name="description">The exact static descriptor.</param>
    /// <returns>A typed resource contract.</returns>
    public static GraphicsResourceDescriptor<IGraphicsTexture> Texture(TextureDesc description)
    {
        ArgumentNullException.ThrowIfNull(description);
        var check = new GraphicsPipelineTemplateBuilder();
        check.CreateTexture(description);
        TextureDesc copy = description with { };
        return new(copy, (builder, name, input) => input ? builder.InputTexture(copy, name) : builder.CreateTexture(copy, name), resource => resource.Width == copy.Width && resource.Height == copy.Height && resource.Format == copy.Format && resource.Usage == copy.Usage && resource.MipLevels == copy.MipLevels && resource.ArrayLayers == copy.ArrayLayers, (binding, symbol, input) => binding.Textures.Add((GraphicsTemplateTexture)symbol, binding.Builder.BindInputTexture(input)), (context, symbol) => context.Context.GetTexture(context.Texture((GraphicsTemplateTexture)symbol)));
    }

    /// <summary>Copies an unmanaged element buffer descriptor.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="description">The exact static descriptor.</param>
    /// <returns>A typed resource contract.</returns>
    public static GraphicsResourceDescriptor<IGraphicsBuffer<T>> Buffer<T>(BufferDesc<T> description)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(description);
        var check = new GraphicsPipelineTemplateBuilder();
        check.CreateBuffer(description);
        _ = checked(description.Count * (ulong)System.Runtime.CompilerServices.Unsafe.SizeOf<T>());
        BufferDesc<T> copy = description with { };
        return new(copy, (builder, name, input) => input ? builder.InputBuffer(copy, name) : builder.CreateBuffer(copy, name), resource => resource.Count == copy.Count && resource.Usage == copy.Usage && resource.Memory == copy.Memory, (binding, symbol, input) => binding.Arguments.Set(((GraphicsTemplateBuffer<T>)symbol).Binding!, binding.Builder.GetOrImportBuffer((IGraphicsBuffer<T>)input.Resource, input.Initial.Scope)), (context, symbol) => context.Context.GetBuffer(context.Buffer((GraphicsTemplateBuffer<T>)symbol)));
    }

    /// <summary>Declares generated shader data with its immutable ABI artifact.</summary>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="artifact">The generated ABI artifact.</param>
    /// <param name="count">The positive logical element count.</param>
    /// <param name="memory">The allocation memory purpose.</param>
    /// <returns>A typed resource contract.</returns>
    public static GraphicsResourceDescriptor<IGraphicsShaderDataBuffer<T>> ShaderData<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory = MemoryPreference.Automatic)
        where T : struct, IShaderArguments
    {
        ArgumentNullException.ThrowIfNull(artifact);
        var check = new GraphicsPipelineTemplateBuilder();
        check.ShaderDataBuffer<T>(artifact, count, memory: memory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(T.TransferSize);
        _ = checked(count * (ulong)T.TransferSize);
        if (count > int.MaxValue || T.ReferenceCount < 0 || T.ReferenceCount > T.TransferSize / 16)
        {
            throw new ArgumentException("Shader-data count or static transfer schema is invalid.");
        }

        return new((artifact, count, memory), (builder, name, input) => builder.ShaderDataBuffer<T>(artifact, count, name, input, memory), resource => resource.Count == count && resource.Memory == memory && resource.ShaderElementStrideInBytes == (ulong)T.TransferSize && resource.SizeInBytes == checked(count * (ulong)T.TransferSize), (binding, symbol, input) => binding.Arguments.Set(((GraphicsTemplateShaderDataBuffer<T>)symbol).Binding!, binding.Builder.GetOrImportShaderDataBuffer((IGraphicsShaderDataBuffer<T>)input.Resource, input.Initial.Scope)), (context, symbol) => context.Context.GetShaderDataBuffer(context.ShaderDataBuffer((GraphicsTemplateShaderDataBuffer<T>)symbol)));
    }

    internal abstract object Declare(GraphicsPipelineTemplateBuilder builder, string name, bool input);

    internal abstract void Bind(GraphicsNativeBinding binding, object symbol, GraphicsNativeInput input);

    internal abstract bool Accepts(object resource);

    internal bool Compatible(GraphicsResourceDescriptor other) => GetType() == other.GetType() && Equals(Recipe, other.Recipe);
}
