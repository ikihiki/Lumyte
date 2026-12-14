using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.RenderGraph.Tests;

internal sealed class TestTexture : IGraphicsTexture
{
    public uint Width { get; init; } = 16;

    public uint Height { get; init; } = 16;

    public uint MipLevels { get; init; } = 3;

    public uint ArrayLayers { get; init; } = 2;

    public TextureFormat Format { get; init; } = TextureFormat.Rgba8Unorm;

    public TextureUsage Usage { get; init; } = TextureUsage.CopySource | TextureUsage.CopyDestination | TextureUsage.RenderAttachment | TextureUsage.Sampled;

    internal List<string>? Lifetime { get; init; }

    internal int DisposeFailuresRemaining { get; set; }

    internal int DisposeAttempts { get; private set; }

    internal bool Disposed { get; private set; }

    public (uint Width, uint Height) GetMipSize(uint mipLevel) => (Width >> (int)mipLevel, Height >> (int)mipLevel);

    public IGraphicsTextureView CreateView(TextureViewDesc? desc = null) => new TestTextureView(this, Lifetime, desc);

    public void Dispose()
    {
        DisposeAttempts++;
        if (DisposeFailuresRemaining > 0)
        {
            DisposeFailuresRemaining--;
            throw new InvalidOperationException("Simulated release failure.");
        }

        Disposed = true;
        Lifetime?.Add("texture");
    }
}
