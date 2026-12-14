using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.RenderGraph.Tests;

internal sealed class TestTextureView(IGraphicsTexture texture, List<string>? lifetime, TextureViewDesc? desc = null) : IGraphicsTextureView
{
    public IGraphicsTexture Texture => texture;

    public TextureViewInfo Info => new()
    {
        Format = texture.Format,
        Dimension = TextureViewDimension.D2,
        BaseMipLevel = desc?.BaseMipLevel ?? 0,
        MipLevelCount = desc?.MipLevelCount ?? 1,
        BaseArrayLayer = desc?.BaseArrayLayer ?? 0,
        ArrayLayerCount = desc?.ArrayLayerCount ?? 1,
    };

    public void Dispose() => lifetime?.Add("view");
}
