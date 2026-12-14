using Lumyte.Graphics.Abstractions;

using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Provides standalone RenderGraph functionality.</summary>
public sealed class RenderGraphTexture : RenderGraphResource
{
    internal RenderGraphTexture(RenderGraph owner, GraphicsTemplateTexture symbol)
        : base(owner, symbol)
    {
    }

    /// <summary>Gets provides standalone RenderGraph functionality.</summary>
    public TextureDesc Description => ((GraphicsTemplateTexture)Symbol).Description;
}
