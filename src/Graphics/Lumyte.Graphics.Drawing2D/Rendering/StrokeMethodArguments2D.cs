using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal partial record struct StrokeMethodArguments2D : IShaderArguments
{
    private TransferData _data;

    public StrokeMethodArguments2D(IGpuRef<Vector4> geometry, IGpuRef<Vector4> frame, Vector2 size, uint first)
    {
        _data = new() { Size = size, First = first };
        Geometry = geometry;
        Frame = frame;
    }

    public IGpuRef<Vector4> Geometry { get; set; }

    public IGpuRef<Vector4> Frame { get; set; }

    public partial Vector2 Size { get; set; }

    public partial uint First { get; set; }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Geometry;
        public ShaderReferenceSlot Frame;
        public Vector2 Size;
        public uint First;
    }
}
