using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

[StructLayout(LayoutKind.Sequential)]
internal readonly partial record struct DistanceFieldRectanglePlacement2D(Vector4 PlacementLinear, Vector4 PlacementOffset, Vector4 ViewportLinear, Vector4 ViewportBounds) : IShaderArguments;

[StructLayout(LayoutKind.Sequential)]
internal readonly partial record struct DistanceFieldRectangleReference2D(uint Record, uint Placement) : IShaderArguments;

internal partial record struct DistanceFieldRectangleBatch2D : IShaderArguments
{
    private TransferData _data;

    public IGpuRef<DistanceFieldRectangleRecord2D> Records { get; set; }

    public IGpuRef<DistanceFieldBinding2D> Bindings { get; set; }

    public IGpuRef<DistanceFieldRectanglePlacement2D> Placements { get; set; }

    public IGpuRef<DistanceFieldRectangleReference2D> References { get; set; }

    public partial Vector2 TargetSize { get; set; }

    public partial uint FirstReference { get; set; }

    public partial uint Padding { get; set; }

    public partial Vector4 Translation { get; set; }

    static string IShaderArguments.RootParameter => "batchArguments";

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Records;
        public ShaderReferenceSlot Bindings;
        public ShaderReferenceSlot Placements;
        public ShaderReferenceSlot References;
        public Vector2 TargetSize;
        public uint FirstReference;
        public uint Padding;
        public Vector4 Translation;
    }
}
