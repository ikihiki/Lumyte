using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Projects normal template invocations using the same author-owned resource handles.</summary>
public static class RenderGraphTemplateInstanceExtensions
{
    /// <summary>Projects a checked image symbol into its admitted invocation.</summary>
    /// <param name="instance">The normal typed-template invocation.</param>
    /// <param name="texture">The template author's handle.</param>
    /// <returns>The common execution identity for intentional composition.</returns>
    public static GraphicsPipelineTexture Texture(this GraphicsPipelineTemplateInstance instance, RenderGraphTexture texture)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(texture);
        return instance.Texture((GraphicsTemplateTexture)texture.Symbol);
    }

    /// <summary>Projects checked raw storage into its admitted invocation.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="instance">The normal invocation.</param>
    /// <param name="buffer">The template author's handle.</param>
    /// <returns>The common execution identity.</returns>
    public static GraphicsPipelineBuffer<T> Buffer<T>(this GraphicsPipelineTemplateInstance instance, RenderGraphBuffer<T> buffer)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(buffer);
        return instance.Buffer((GraphicsTemplateBuffer<T>)buffer.Symbol);
    }

    /// <summary>Projects checked shader data into its admitted invocation.</summary>
    /// <typeparam name="T">The shader argument type.</typeparam>
    /// <param name="instance">The normal invocation.</param>
    /// <param name="buffer">The template author's handle.</param>
    /// <returns>The common execution identity.</returns>
    public static GraphicsPipelineShaderDataBuffer<T> ShaderDataBuffer<T>(this GraphicsPipelineTemplateInstance instance, RenderGraphShaderData<T> buffer)
        where T : struct, IShaderArguments
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(buffer);
        return instance.ShaderDataBuffer((GraphicsTemplateShaderDataBuffer<T>)buffer.Symbol);
    }
}
