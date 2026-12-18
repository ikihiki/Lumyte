using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Virtualization.Tests;

/// <summary>Injects one destruction failure while preserving the owned recording texture.</summary>
internal sealed class ThrowOnceTexture(IGraphicsTexture inner) : IGraphicsTexture
{
    private bool _failed;

    public uint Width => inner.Width;

    public uint Height => inner.Height;

    public uint MipLevels => inner.MipLevels;

    public uint ArrayLayers => inner.ArrayLayers;

    public TextureFormat Format => inner.Format;

    public TextureUsage Usage => inner.Usage;

    public (uint Width, uint Height) GetMipSize(uint mipLevel) => inner.GetMipSize(mipLevel);

    public IGraphicsTextureView CreateView(TextureViewDesc? desc = null) => inner.CreateView(desc);

    public void Dispose()
    {
        if (!_failed)
        {
            _failed = true;
            throw new InvalidOperationException("Injected image destruction failure.");
        }

        inner.Dispose();
    }
}
