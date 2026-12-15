using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks the extended borrowed lifetime required by cached native views.</summary>
public sealed partial class GraphicsSessionBorrowTests
{
    private sealed record Sample(GraphicsResourceValue<IGraphicsTexture> Image);

    private sealed class StrictTexture : IGraphicsTexture
    {
        public uint Width => 4;

        public uint Height => 4;

        public uint MipLevels => 1;

        public uint ArrayLayers => 1;

        public TextureFormat Format => TextureFormat.Rgba8Unorm;

        public TextureUsage Usage => TextureUsage.Sampled;

        internal int Views { get; private set; }

        public (uint Width, uint Height) GetMipSize(uint mipLevel) => (4, 4);

        public IGraphicsTextureView CreateView(TextureViewDesc? desc = null)
        {
            Views++;
            return new StrictView(this);
        }

        public void Dispose()
        {
            if (Views != 0)
            {
                throw new InvalidOperationException("Release dependent native views before the image.");
            }
        }

        private sealed class StrictView(StrictTexture texture) : IGraphicsTextureView
        {
            private bool _disposed;

            public IGraphicsTexture Texture => texture;

            public TextureViewInfo Info => new() { Format = texture.Format, Dimension = TextureViewDimension.D2, BaseMipLevel = 0, BaseArrayLayer = 0, MipLevelCount = 1, ArrayLayerCount = 1 };

            public void Dispose()
            {
                if (!_disposed)
                {
                    texture.Views--;
                    _disposed = true;
                }
            }
        }
    }
}
