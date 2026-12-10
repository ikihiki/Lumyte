using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal partial record struct StrokeComputeArguments2D : IShaderArguments
{
    private TransferData _data;

    public StrokeComputeArguments2D(IGpuRef<Vector4> geometry, IGpuRef<Vector4> frame, IGpuRef<uint> coverage, uint first, uint tasks, uint maximumPrimitives, uint tuning)
    {
        _data = new() { First = first, Tasks = tasks, MaximumPrimitives = maximumPrimitives, Tuning = tuning };
        Geometry = geometry;
        Frame = frame;
        Coverage = coverage;
    }

    public IGpuRef<Vector4> Geometry { get; set; }

    public IGpuRef<Vector4> Frame { get; set; }

    public IGpuRef<uint> Coverage { get; set; }

    public partial uint First { get; set; }

    public partial uint Tasks { get; set; }

    public partial uint MaximumPrimitives { get; set; }

    public partial uint Tuning { get; set; }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Geometry;
        public ShaderReferenceSlot Frame;
        public ShaderReferenceSlot Coverage;
        public uint First;
        public uint Tasks;
        public uint MaximumPrimitives;
        public uint Tuning;
    }
}
