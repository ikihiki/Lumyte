using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Provides explicit device-free composition on the same resource author.</summary>
public sealed partial class RenderGraph
{
    /// <summary>Declares an external image acquired by the input-stage contract on each invocation.</summary>
    /// <param name="description">The exact descriptor.</param>
    /// <param name="name">The static name.</param>
    /// <returns>The author-owned symbolic image handle.</returns>
    internal RenderGraphTexture InputTexture(TextureDesc description, string name = "input")
    {
        CheckDeviceFree();
        return new(this, _adapter.InputTexture(description, name));
    }

    /// <summary>Declares external typed storage acquired per invocation.</summary>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="description">The exact descriptor.</param>
    /// <param name="name">The static name.</param>
    /// <returns>The symbolic storage handle.</returns>
    internal RenderGraphBuffer<T> InputBuffer<T>(BufferDesc<T> description, string name = "buffer-input")
        where T : unmanaged
    {
        CheckDeviceFree();
        return new(this, _adapter.InputBuffer(description, name));
    }

    /// <summary>Declares external shader-data storage acquired per invocation.</summary>
    /// <typeparam name="T">The shader argument type.</typeparam>
    /// <param name="artifact">The transfer ABI.</param>
    /// <param name="count">The element count.</param>
    /// <param name="name">The static name.</param>
    /// <param name="memory">The exact memory purpose.</param>
    /// <returns>The symbolic shader-data handle.</returns>
    internal RenderGraphShaderData<T> InputShaderDataBuffer<T>(ShaderArtifact artifact, ulong count, string name = "shader-data-input", MemoryPreference memory = MemoryPreference.Automatic)
        where T : struct, IShaderArguments
    {
        CheckDeviceFree();
        return new(this, _adapter.ShaderDataBuffer<T>(artifact, count, name, true, memory));
    }

    /// <summary>Associates an input image with a logical input-stage field.</summary>
    /// <typeparam name="TInput">The logical payload type.</typeparam>
    /// <param name="texture">The symbolic input.</param>
    /// <param name="read">The logical projection.</param>
    /// <returns>The checked schema field.</returns>
    internal GraphicsResourceField<TInput, IGraphicsTexture> TextureField<TInput>(RenderGraphTexture texture, Func<TInput, GraphicsResourceValue<IGraphicsTexture>> read)
    {
        CheckDeviceFree();
        CheckOwner(texture);
        return _adapter.TextureField((GraphicsTemplateTexture)texture.Symbol, read);
    }

    /// <summary>Associates input storage with a logical input-stage field.</summary>
    /// <typeparam name="TInput">The logical payload type.</typeparam>
    /// <typeparam name="T">The unmanaged element type.</typeparam>
    /// <param name="buffer">The symbolic input.</param>
    /// <param name="read">The logical projection.</param>
    /// <returns>The checked schema field.</returns>
    internal GraphicsResourceField<TInput, IGraphicsBuffer<T>> BufferField<TInput, T>(RenderGraphBuffer<T> buffer, Func<TInput, GraphicsResourceValue<IGraphicsBuffer<T>>> read)
        where T : unmanaged
    {
        CheckDeviceFree();
        CheckOwner(buffer);
        return _adapter.BufferField((GraphicsTemplateBuffer<T>)buffer.Symbol, read);
    }

    /// <summary>Associates input shader data with a logical input-stage field.</summary>
    /// <typeparam name="TInput">The logical payload type.</typeparam>
    /// <typeparam name="T">The shader argument type.</typeparam>
    /// <param name="buffer">The symbolic input.</param>
    /// <param name="read">The logical projection.</param>
    /// <returns>The checked schema field.</returns>
    internal GraphicsResourceField<TInput, IGraphicsShaderDataBuffer<T>> ShaderDataField<TInput, T>(RenderGraphShaderData<T> buffer, Func<TInput, GraphicsResourceValue<IGraphicsShaderDataBuffer<T>>> read)
        where T : struct, IShaderArguments
    {
        CheckDeviceFree();
        CheckOwner(buffer);
        return _adapter.ShaderDataField((GraphicsTemplateShaderDataBuffer<T>)buffer.Symbol, read);
    }

    /// <summary>Freezes this device-free author into a normal reusable typed pipeline template.</summary>
    /// <typeparam name="TFrame">The per-invocation frame type.</typeparam>
    /// <typeparam name="TInput">The logical input payload type.</typeparam>
    /// <param name="inputStage">The stage owning explicit acquisition and projection.</param>
    /// <returns>The ordinary reusable typed template.</returns>
    internal GraphicsPipelineTemplate<TFrame, RenderGraphOutput> CompileToTemplate<TFrame, TInput>(GraphicsInputStage<TFrame, TInput> inputStage)
    {
        CheckDeviceFree();
        ArgumentNullException.ThrowIfNull(inputStage);
        _closed = true;
        return _adapter.Compile(inputStage);
    }
}
