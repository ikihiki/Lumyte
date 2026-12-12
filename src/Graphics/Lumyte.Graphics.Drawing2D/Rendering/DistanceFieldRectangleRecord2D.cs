using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

// Internal, lossless lowering of a rectangle with a solid distance-field paint.
// The original affine rows remain intact. InverseX.w carries a binding index;
// InverseY.w carries sampling flags and ImageInverseX.w carries the placement index.
[StructLayout(LayoutKind.Explicit, Size = 144)]
internal readonly partial record struct DistanceFieldRectangleRecord2D(
    [field: FieldOffset(0)] Vector4 DeviceBounds,
    [field: FieldOffset(16)] Vector4 InverseX,
    [field: FieldOffset(32)] Vector4 InverseY,
    [field: FieldOffset(48)] Vector4 Shape0,
    [field: FieldOffset(64)] Vector4 ImageInverseX,
    [field: FieldOffset(80)] Vector4 ImageInverseY,
    [field: FieldOffset(96)] Vector4 Source,
    [field: FieldOffset(112)] Vector4 TextureSizeAndRange,
    [field: FieldOffset(128)] Vector4 Color) : IShaderArguments;

internal partial record struct DistanceFieldBinding2D : IShaderArguments
{
    private TransferData _data;

    internal DistanceFieldBinding2D(IGpuRef<IGraphicsTextureView> texture, IGpuRef<IGraphicsSampler> sampler)
    {
        _data = default;
        Texture = texture;
        Sampler = sampler;
    }

    public IGpuRef<IGraphicsTextureView> Texture { get; set; }

    public IGpuRef<IGraphicsSampler> Sampler { get; set; }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Texture;
        public ShaderReferenceSlot Sampler;
    }
}
