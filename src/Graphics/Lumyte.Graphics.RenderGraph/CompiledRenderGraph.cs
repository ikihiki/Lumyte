using Lumyte.Graphics.Abstractions;

using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Provides standalone RenderGraph functionality.</summary>
public sealed class CompiledRenderGraph : IDisposable, IAsyncDisposable
{
    private readonly RenderGraph _owner;

    private readonly CompiledGraphicsPipeline _plan;

    private readonly GraphicsPipelineTemplateInstance _instance;

    internal CompiledRenderGraph(RenderGraph owner, CompiledGraphicsPipeline plan, GraphicsPipelineTemplateInstance instance)
    {
        _owner = owner;
        _plan = plan;
        _instance = instance;
    }

    /// <summary>Gets provides standalone RenderGraph functionality.</summary>
    public IReadOnlyList<string> PassNames => _plan.PassNames;

    /// <summary>Gets provides standalone RenderGraph functionality.</summary>
    public IReadOnlyList<string> CulledPassNames => _plan.CulledPassNames;

    /// <summary>Executes the graph using internally owned commands and awaits successful GPU completion.</summary>
    /// <param name="cancellationToken">Cancellation before submission or after safe GPU drain.</param>
    /// <returns>The completed execution.</returns>
    public ValueTask ExecuteAsync(CancellationToken cancellationToken = default) => _plan.ExecuteAsync(cancellationToken);

    /// <summary>Asynchronously drains pending execution and releases owned graph resources.</summary>
    /// <returns>The completed retirement.</returns>
    public ValueTask DisposeAsync() => _plan.DisposeAsync();

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="texture">The texture value.</param>
    public IGraphicsTexture GetTexture(RenderGraphTexture texture)
    {
        _owner.CheckOwner(texture);
        return _plan.GetTexture(_instance.Texture((GraphicsTemplateTexture)texture.Symbol));
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="buffer">The buffer value.</param>
    public IGraphicsBuffer<T> GetBuffer<T>(RenderGraphBuffer<T> buffer)
    where T : unmanaged
    {
        _owner.CheckOwner(buffer);
        return _plan.GetBuffer(_instance.Buffer((GraphicsTemplateBuffer<T>)buffer.Symbol));
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="buffer">The buffer value.</param>
    public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(RenderGraphShaderData<T> buffer)
    where T : struct, IShaderArguments
    {
        _owner.CheckOwner(buffer);
        return _plan.GetShaderDataBuffer(_instance.ShaderDataBuffer((GraphicsTemplateShaderDataBuffer<T>)buffer.Symbol));
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="texture">The texture value.</param>
    public TextureState GetFinalTextureState(RenderGraphTexture texture)
    {
        _owner.CheckOwner(texture);
        return _plan.GetFinalTextureState(_instance.Texture((GraphicsTemplateTexture)texture.Symbol));
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="texture">The texture value.</param>
    public BarrierScope GetFinalScope(RenderGraphTexture texture)
    {
        _owner.CheckOwner(texture);
        return _plan.GetFinalScope(_instance.Texture((GraphicsTemplateTexture)texture.Symbol));
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="buffer">The buffer value.</param>
    public BarrierScope GetFinalScope<T>(RenderGraphBuffer<T> buffer)
    where T : unmanaged
    {
        _owner.CheckOwner(buffer);
        return _plan.GetFinalScope(_instance.Buffer((GraphicsTemplateBuffer<T>)buffer.Symbol));
    }

    /// <summary>Returns the declared final synchronization scope of shader data.</summary>
    /// <typeparam name="T">The shader argument type.</typeparam>
    /// <param name="buffer">The graph-owned shader-data handle.</param>
    /// <returns>The final synchronization scope.</returns>
    public BarrierScope GetFinalScope<T>(RenderGraphShaderData<T> buffer)
        where T : struct, IShaderArguments
    {
        _owner.CheckOwner(buffer);
        return _plan.GetFinalScope(_instance.ShaderDataBuffer((GraphicsTemplateShaderDataBuffer<T>)buffer.Symbol));
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    public void Dispose() => _plan.Dispose();

    internal void Record(IGraphicsCommandBuffer commands) => _plan.Record(commands);

    internal ValueTask RecordAsync(IGraphicsCommandBuffer commands, CancellationToken cancellationToken = default) => _plan.RecordAsync(commands, cancellationToken);
}
