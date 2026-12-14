using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Resolves frozen adapter symbols only during this synchronous recording callback.</summary>
internal sealed class RenderGraphRecordingContext
{
    private readonly GraphicsTemplateContext _context;

    internal RenderGraphRecordingContext(GraphicsTemplateContext context)
    {
        _context = context;
    }

    /// <summary>Gets the borrowed recording command buffer.</summary>
    public IGraphicsCommandBuffer Commands => _context.Context.Commands;

    internal GraphicsPipelineContext Context => _context.Context;

    /// <summary>Resolves the declared adapter resource without creating topology.</summary>
    /// <param name="texture">The symbol owned by this adapter.</param>
    /// <returns>The borrowed allocation.</returns>
    public IGraphicsTexture GetTexture(GraphicsTemplateTexture texture)
        => _context.Context.GetTexture(_context.Texture(texture));

    /// <summary>Resolves the declared adapter resource without creating topology.</summary>
    /// <typeparam name="T">The declared storage element type.</typeparam>
    /// <param name="buffer">The symbol owned by this adapter.</param>
    /// <returns>The borrowed allocation.</returns>
    public IGraphicsBuffer<T> GetBuffer<T>(GraphicsTemplateBuffer<T> buffer)
        where T : unmanaged
        => _context.Context.GetBuffer(_context.Buffer(buffer));

    /// <summary>Resolves the declared adapter resource without creating topology.</summary>
    /// <typeparam name="T">The declared storage element type.</typeparam>
    /// <param name="buffer">The symbol owned by this adapter.</param>
    /// <returns>The borrowed allocation.</returns>
    public IGraphicsShaderDataBuffer<T> GetShaderDataBuffer<T>(GraphicsTemplateShaderDataBuffer<T> buffer)
        where T : struct, IShaderArguments
        => _context.Context.GetShaderDataBuffer(_context.ShaderDataBuffer(buffer));

    /// <summary>Returns a plan-owned view only for this adapter pass's declared static recipe.</summary>
    /// <param name="texture">The declared symbol.</param>
    /// <param name="description">The exact recipe, or the declared normalized default.</param>
    /// <returns>The borrowed view retained through plan retirement.</returns>
    public IGraphicsTextureView CreateTextureView(GraphicsTemplateTexture texture, TextureViewDesc? description = null)
    {
        ArgumentNullException.ThrowIfNull(texture);
        TextureViewDesc requested = GraphicsViewRecipe.Normalize(texture.Description, description);
        if (!_context.Declaration.Uses.Any(use => ReferenceEquals(use.Texture, texture) && (use.View is not null || use.State is TextureState.ColorAttachment or TextureState.DepthStencilAttachment or TextureState.Sampled) && GraphicsViewRecipe.Normalize(texture.Description, use.View) == requested))
        {
            throw new ArgumentException("View recipe was not declared by this adapter pass.", nameof(description));
        }

        return _context.Context.CreateTextureView(_context.Texture(texture), requested);
    }

    internal GraphicsPipelineTexture Texture(GraphicsTemplateTexture texture) => _context.Texture(texture);
}
