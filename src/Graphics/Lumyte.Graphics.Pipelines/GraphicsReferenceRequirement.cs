using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Describes an exact opaque GPU reference required before CPU packing.</summary>
public abstract record GraphicsReferenceRequirement
{
    private protected GraphicsReferenceRequirement()
    {
    }

    /// <summary>Declares a sampled texture view reference.</summary>
    /// <typeparam name="T">The payload type.</typeparam>
    /// <param name="field">The declared texture field.</param>
    /// <param name="view">The exact sampled view.</param>
    /// <returns>The copied reference requirement.</returns>
    public static GraphicsReferenceRequirement Texture<T>(GraphicsResourceField<T, IGraphicsTexture> field, TextureViewDesc view)
    {
        ArgumentNullException.ThrowIfNull(field);
        return new ResourceReference(field, new GraphicsResourceRange(view));
    }

    /// <summary>Declares a raw buffer element reference.</summary>
    /// <typeparam name="TPayload">The payload type.</typeparam>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="field">The declared buffer field.</param>
    /// <param name="offset">The first element.</param>
    /// <param name="count">The positive count.</param>
    /// <returns>The immutable reference requirement.</returns>
    public static GraphicsReferenceRequirement Buffer<TPayload, T>(GraphicsResourceField<TPayload, IGraphicsBuffer<T>> field, ulong offset, ulong count)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(field);
        return new ResourceReference(field, new GraphicsResourceRange(offset, count));
    }

    /// <summary>Declares a generated shader-data element reference.</summary>
    /// <typeparam name="TPayload">The payload type.</typeparam>
    /// <typeparam name="T">The generated argument type.</typeparam>
    /// <param name="field">The declared shader-data field.</param>
    /// <param name="offset">The first element.</param>
    /// <param name="count">The positive count.</param>
    /// <returns>The immutable reference requirement.</returns>
    public static GraphicsReferenceRequirement ShaderData<TPayload, T>(GraphicsResourceField<TPayload, IGraphicsShaderDataBuffer<T>> field, ulong offset, ulong count)
        where T : struct, IShaderArguments
    {
        ArgumentNullException.ThrowIfNull(field);
        return new ResourceReference(field, new GraphicsResourceRange(offset, count));
    }

    /// <summary>Declares a sampler reference with an immutable recipe.</summary>
    /// <param name="description">The sampler descriptor.</param>
    /// <returns>The copied sampler requirement.</returns>
    public static GraphicsReferenceRequirement Sampler(SamplerDesc description)
    {
        ArgumentNullException.ThrowIfNull(description);
        return new SamplerReference(description with { });
    }

    internal sealed record ResourceReference(GraphicsResourceField Field, GraphicsResourceRange Range) : GraphicsReferenceRequirement;

    internal sealed record SamplerReference(SamplerDesc Description) : GraphicsReferenceRequirement;
}
