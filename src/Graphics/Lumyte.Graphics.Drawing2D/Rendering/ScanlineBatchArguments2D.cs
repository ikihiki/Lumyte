using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal partial record struct ScanlineBatchArguments2D : IShaderArguments
{
    private TransferData _data;

    internal ScanlineBatchArguments2D(IGpuRef<StrokeComputeArguments2D> packets, uint first, uint count, uint tasks, uint maximumPrimitives)
    {
        Packets = packets;
        _data = new() { First = first, Count = count, Tasks = tasks, MaximumPrimitives = maximumPrimitives };
    }

    public IGpuRef<StrokeComputeArguments2D> Packets { get; set; }

    public partial uint First { get; set; }

    public partial uint Count { get; set; }

    public partial uint Tasks { get; set; }

    public partial uint MaximumPrimitives { get; set; }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Packets;
        public uint First;
        public uint Count;
        public uint Tasks;
        public uint MaximumPrimitives;
    }
}
