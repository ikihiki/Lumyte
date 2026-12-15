using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Verifies immutable recording, transactional validation, and public image contracts.</summary>
public sealed partial class ModelTests
{
    private sealed class ModelTexture : IGraphicsTexture
    {
        public uint Width => 16;

        public uint Height => 16;

        public uint MipLevels => 2;

        public uint ArrayLayers => 1;

        public TextureFormat Format => TextureFormat.Rgba8Unorm;

        public TextureUsage Usage => TextureUsage.Sampled;

        public (uint Width, uint Height) GetMipSize(uint mipLevel) => (Width >> (int)mipLevel, Height >> (int)mipLevel);

        public IGraphicsTextureView CreateView(TextureViewDesc? desc = null) => new ModelView(this, desc?.BaseMipLevel ?? 0);

        public void Dispose()
        {
        }
    }

    private sealed class ModelView(IGraphicsTexture texture, uint mip) : IGraphicsTextureView
    {
        public IGraphicsTexture Texture { get; } = texture;

        public TextureViewInfo Info { get; } = new()
        {
            Format = texture.Format,
            Dimension = TextureViewDimension.D2,
            BaseMipLevel = mip,
            MipLevelCount = 1,
            BaseArrayLayer = 0,
            ArrayLayerCount = 1,
        };

        public void Dispose()
        {
        }
    }

    private sealed class ModelSampler(SamplerDesc desc) : IGraphicsSampler
    {
        public SamplerDesc Desc { get; } = desc;

        public void Dispose()
        {
        }
    }
}
