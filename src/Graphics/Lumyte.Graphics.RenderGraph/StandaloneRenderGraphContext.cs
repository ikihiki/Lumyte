using Lumyte.Graphics.Abstractions;

using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Provides standalone RenderGraph functionality.</summary>
public sealed class StandaloneRenderGraphContext
{
    private readonly RenderGraph _owner;

    private readonly RenderGraphRecordingContext _context;

    internal StandaloneRenderGraphContext(RenderGraph owner, RenderGraphRecordingContext context)
    {
        _owner = owner;
        _context = context;
    }

    /// <summary>Gets provides standalone RenderGraph functionality.</summary>
    public IGraphicsCommandBuffer Commands => _context.Commands;

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="texture">The texture value.</param>
    public IGraphicsTexture GetTexture(RenderGraphTexture texture)
    {
        _owner.CheckOwner(texture);
        return _context.GetTexture((GraphicsTemplateTexture)texture.Symbol);
    }

    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="texture">The texture value.</param>
    /// <param name="description">The description value.</param>
    public IGraphicsTextureView CreateTextureView(RenderGraphTexture texture, TextureViewDesc? description = null)
    {
        _owner.CheckOwner(texture);
        return _context.CreateTextureView((GraphicsTemplateTexture)texture.Symbol, description);
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="buffer">The buffer value.</param>
    public IGraphicsBuffer<T> GetBuffer<T>(RenderGraphBuffer<T> buffer)
    where T : unmanaged
    {
        _owner.CheckOwner(buffer);
        return _context.GetBuffer((GraphicsTemplateBuffer<T>)buffer.Symbol);
    }

    /// <typeparam name="T">The T value.</typeparam>
    /// <summary>Provides standalone RenderGraph functionality.</summary>
    /// <returns>The graph result.</returns>
    /// <param name="buffer">The buffer value.</param>
    public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(RenderGraphShaderData<T> buffer)
    where T : struct, IShaderArguments
    {
        _owner.CheckOwner(buffer);
        return _context.GetShaderDataBuffer((GraphicsTemplateShaderDataBuffer<T>)buffer.Symbol);
    }
}
