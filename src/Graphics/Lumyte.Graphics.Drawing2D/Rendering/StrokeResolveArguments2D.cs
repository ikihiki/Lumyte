using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal partial record struct StrokeResolveArguments2D : IShaderArguments
{
    private TransferData _data;

    public StrokeResolveArguments2D(IGpuRef<Vector4> frame, IGpuRef<IGraphicsTextureView> atlas, IGpuRef<IGraphicsSampler> sampler, Vector2 size, Vector2 atlasSize, uint first, Matrix3x2? presentation = null, uint cacheMode = 0)
    {
        Matrix3x2 transform = presentation ?? Matrix3x2.Identity;
        _data = new() { Projection = new(transform.M11, transform.M21, transform.M12, transform.M22), Translation = transform.Translation, Size = size, AtlasSize = atlasSize, First = first, CacheMode = cacheMode };
        Frame = frame;
        Atlas = atlas;
        Sampler = sampler;
    }

    public IGpuRef<Vector4> Frame { get; set; }

    public IGpuRef<IGraphicsTextureView> Atlas { get; set; }

    public IGpuRef<IGraphicsSampler> Sampler { get; set; }

    public partial Vector2 Size { get; set; }

    public partial Vector2 AtlasSize { get; set; }

    public partial Vector4 Projection { get; set; }

    public partial Vector2 Translation { get; set; }

    public partial uint First { get; set; }

    public partial uint CacheMode { get; set; }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Frame;
        public ShaderReferenceSlot Atlas;
        public ShaderReferenceSlot Sampler;
        public Vector2 Size;
        public Vector2 AtlasSize;
        public Vector4 Projection;
        public Vector2 Translation;
        public uint First;
        public uint CacheMode;
    }
}
