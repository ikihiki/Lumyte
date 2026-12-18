using Lumyte.Graphics.Abstractions;

namespace Lumyte.Tests.Graphics;

internal sealed class CpuView(Fake3D owner, CpuTexture texture, TextureViewInfo info) : CpuResource(owner), IGraphicsTextureView
{
    public IGraphicsTexture Texture => texture;

    public TextureViewInfo Info => info;

    public override void Dispose()
    {
        if (Disposed)
        {
            return;
        }

        texture.ReleaseView();
        base.Dispose();
    }
}
