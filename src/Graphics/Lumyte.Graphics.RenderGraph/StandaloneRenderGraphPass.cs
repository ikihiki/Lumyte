using Lumyte.Graphics.Abstractions;

using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Provides standalone RenderGraph functionality.</summary>
public sealed class StandaloneRenderGraphPass
{
    private readonly RenderGraph _owner;

    private readonly RenderGraphPass _pass;

    internal StandaloneRenderGraphPass(RenderGraph owner, RenderGraphPass pass)
    {
        _owner = owner;
        _pass = pass;
    }

    /// <summary>Gets provides standalone RenderGraph functionality.</summary>
    public string Name => _pass.Name;

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="texture">The texture value.</param>
    /// <param name="state">The state value.</param>
    /// <param name="scope">The scope value.</param>
    /// <param name="discard">The discard value.</param>
    public StandaloneRenderGraphPass UseTexture(RenderGraphTexture texture, TextureState state, BarrierScope scope, bool discard = false)
    {
        _owner.Check(texture);
        _pass.UseTexture(texture.Symbol as GraphicsTemplateTexture ?? throw new ArgumentException("Invalid texture."), state, scope, discard);
        return this;
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="texture">The texture value.</param>
    /// <param name="view">The view value.</param>
    /// <param name="state">The state value.</param>
    /// <param name="scope">The scope value.</param>
    /// <param name="discard">The discard value.</param>
    public StandaloneRenderGraphPass UseTexture(RenderGraphTexture texture, TextureViewDesc view, TextureState state, BarrierScope scope, bool discard = false)
    {
        _owner.Check(texture);
        _pass.UseTexture((GraphicsTemplateTexture)texture.Symbol, view, state, scope, discard);
        return this;
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="texture">The texture value.</param>
    /// <param name="view">The view value.</param>
    /// <param name="scope">The scope value.</param>
    public StandaloneRenderGraphPass UseTextureView(RenderGraphTexture texture, TextureViewDesc view, BarrierScope scope)
    {
        _owner.Check(texture);
        _pass.UseTextureView((GraphicsTemplateTexture)texture.Symbol, view, scope);
        return this;
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="buffer">The buffer value.</param>
    /// <param name="scope">The scope value.</param>
    /// <param name="offset">The offset value.</param>
    /// <param name="count">The count value.</param>
    /// <param name="discard">The discard value.</param>
    public StandaloneRenderGraphPass UseBuffer<T>(RenderGraphBuffer<T> buffer, BarrierScope scope, ulong offset = 0, ulong? count = null, bool discard = false)
    where T : unmanaged
    {
        _owner.Check(buffer);
        _pass.UseBuffer((GraphicsTemplateBuffer<T>)buffer.Symbol, scope, offset, count, discard);
        return this;
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="buffer">The buffer value.</param>
    /// <param name="scope">The scope value.</param>
    /// <param name="offset">The offset value.</param>
    /// <param name="count">The count value.</param>
    /// <param name="discard">The discard value.</param>
    public StandaloneRenderGraphPass UseShaderDataBuffer<T>(RenderGraphShaderData<T> buffer, BarrierScope scope, ulong offset = 0, ulong? count = null, bool discard = false)
    where T : struct, IShaderArguments
    {
        _owner.Check(buffer);
        _pass.UseShaderDataBuffer((GraphicsTemplateShaderDataBuffer<T>)buffer.Symbol, scope, offset, count, discard);
        return this;
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="description">The description value.</param>
    public StandaloneRenderGraphPass UseSampler(SamplerDesc description)
    {
        _owner.Check();
        _pass.UseSampler(description);
        return this;
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="pass">The pass value.</param>
    public StandaloneRenderGraphPass DependsOn(StandaloneRenderGraphPass pass)
    {
        _owner.Check();
        ArgumentNullException.ThrowIfNull(pass);
        if (!ReferenceEquals(_owner, pass._owner))
        {
            throw new ArgumentException("Foreign pass.", nameof(pass));
        }

        _pass.DependsOn(pass._pass);
        return this;
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    public StandaloneRenderGraphPass KeepAlive()
    {
        _owner.Check();
        _pass.KeepAlive();
        return this;
    }
}
