using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Declares mutable resource accesses only inside the RenderGraph author adapter.</summary>
internal sealed class RenderGraphPass
{
    internal RenderGraphPass(GraphicsTemplatePass symbol)
    {
        Symbol = symbol;
    }

    /// <summary>Gets the diagnostic pass name.</summary>
    public string Name => Symbol.Name;

    internal GraphicsTemplatePass Symbol { get; }

    /// <summary>Updates this adapter pass's UseTexture declaration.</summary>
    /// <param name="texture">The static texture declaration.</param>
    /// <param name="state">The static state declaration.</param>
    /// <param name="scope">The static scope declaration.</param>
    /// <param name="discard">The static discard declaration.</param>
    /// <returns>This adapter declaration.</returns>
    public RenderGraphPass UseTexture(GraphicsTemplateTexture texture, TextureState state, BarrierScope scope, bool discard = false)
    {
        Symbol.UseTexture(texture, state, scope, discard);
        return this;
    }

    /// <summary>Declares an exact static attachment view with allocation-wide hazards.</summary>
    /// <param name="texture">The adapter-owned symbol.</param>
    /// <param name="view">The exact normalized view recipe.</param>
    /// <param name="state">The texture state.</param>
    /// <param name="scope">The actual accesses.</param>
    /// <param name="discard">Whether all contents are overwritten.</param>
    /// <returns>This adapter pass.</returns>
    public RenderGraphPass UseTexture(GraphicsTemplateTexture texture, TextureViewDesc view, TextureState state, BarrierScope scope, bool discard = false)
    {
        Symbol.UseAttachmentView(texture, view, state, scope, discard);
        return this;
    }

    /// <summary>Updates this adapter pass's UseTextureView declaration.</summary>
    /// <param name="texture">The static texture declaration.</param>
    /// <param name="view">The static view declaration.</param>
    /// <param name="scope">The static scope declaration.</param>
    /// <returns>This adapter declaration.</returns>
    public RenderGraphPass UseTextureView(GraphicsTemplateTexture texture, TextureViewDesc view, BarrierScope scope)
    {
        Symbol.UseTextureView(texture, view, scope);
        return this;
    }

    /// <summary>Updates this adapter pass's UseBuffer declaration.</summary>
    /// <typeparam name="T">The storage element type.</typeparam>
    /// <param name="buffer">The static buffer declaration.</param>
    /// <param name="scope">The static scope declaration.</param>
    /// <param name="offset">The static offset declaration.</param>
    /// <param name="count">The static count declaration.</param>
    /// <param name="discard">The static discard declaration.</param>
    /// <returns>This adapter declaration.</returns>
    public RenderGraphPass UseBuffer<T>(GraphicsTemplateBuffer<T> buffer, BarrierScope scope, ulong offset = 0, ulong? count = null, bool discard = false)
        where T : unmanaged
    {
        Symbol.UseBuffer(buffer, scope, offset, count, discard);
        return this;
    }

    /// <summary>Updates this adapter pass's UseShaderDataBuffer declaration.</summary>
    /// <typeparam name="T">The storage element type.</typeparam>
    /// <param name="buffer">The static buffer declaration.</param>
    /// <param name="scope">The static scope declaration.</param>
    /// <param name="offset">The static offset declaration.</param>
    /// <param name="count">The static count declaration.</param>
    /// <param name="discard">The static discard declaration.</param>
    /// <returns>This adapter declaration.</returns>
    public RenderGraphPass UseShaderDataBuffer<T>(GraphicsTemplateShaderDataBuffer<T> buffer, BarrierScope scope, ulong offset = 0, ulong? count = null, bool discard = false)
        where T : struct, IShaderArguments
    {
        Symbol.UseShaderDataBuffer(buffer, scope, offset, count, discard);
        return this;
    }

    /// <summary>Updates this adapter pass's UseSampler declaration.</summary>
    /// <param name="description">The static description declaration.</param>
    /// <returns>This adapter declaration.</returns>
    public RenderGraphPass UseSampler(SamplerDesc description)
    {
        Symbol.UseSampler(description);
        return this;
    }

    /// <summary>Updates this adapter pass's DependsOn declaration.</summary>
    /// <param name="pass">The static pass declaration.</param>
    /// <returns>This adapter declaration.</returns>
    public RenderGraphPass DependsOn(RenderGraphPass pass)
    {
        Symbol.DependsOn(pass.Symbol);
        return this;
    }

    /// <summary>Updates this adapter pass's KeepAlive declaration.</summary>
    /// <returns>This adapter declaration.</returns>
    public RenderGraphPass KeepAlive()
    {
        Symbol.KeepAlive();
        return this;
    }
}
