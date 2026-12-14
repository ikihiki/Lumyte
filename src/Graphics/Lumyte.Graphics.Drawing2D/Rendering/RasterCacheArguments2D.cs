using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal partial record struct RasterCacheArguments2D : IShaderArguments
{
    private TransferData _data;

    public RasterCacheArguments2D(IGpuRef<IGraphicsTextureView> image, IGpuRef<IGraphicsSampler> sampler, Vector2 size, Vector2 origin = default)
    {
        _data = new() { Size = size, Origin = origin };
        Image = image;
        Sampler = sampler;
    }

    public IGpuRef<IGraphicsTextureView> Image { get; set; }

    public IGpuRef<IGraphicsSampler> Sampler { get; set; }

    public partial Vector2 Size { get; set; }

    public partial Vector2 Origin { get; set; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Image;
        public ShaderReferenceSlot Sampler;
        public Vector2 Size;
        public Vector2 Origin;
    }
}
