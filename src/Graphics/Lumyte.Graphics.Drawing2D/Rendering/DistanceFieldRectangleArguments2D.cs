using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal partial record struct DistanceFieldRectangleRange2D : IShaderArguments
{
    private TransferData _data;

    internal DistanceFieldRectangleRange2D(IGpuRef<DistanceFieldRectangleRecord2D> records, IGpuRef<DistanceFieldBinding2D> bindings, uint firstRecord, uint recordCount, Vector2 targetSize, Vector2 pixelOrigin, uint reserved0, uint reserved1)
    {
        Records = records;
        Bindings = bindings;
        _data = new()
        {
            FirstRecord = firstRecord,
            RecordCount = recordCount,
            TargetSize = targetSize,
            PixelOrigin = pixelOrigin,
            Reserved0 = reserved0,
            Reserved1 = reserved1,
        };
    }

    public IGpuRef<DistanceFieldRectangleRecord2D> Records { get; set; }

    public IGpuRef<DistanceFieldBinding2D> Bindings { get; set; }

    public partial uint FirstRecord { get; set; }

    public partial uint RecordCount { get; set; }

    public partial Vector2 TargetSize { get; set; }

    public partial Vector2 PixelOrigin { get; set; }

    public partial uint Reserved0 { get; set; }

    public partial uint Reserved1 { get; set; }

    public partial Vector4 PlacementLinear { get; set; }

    public partial Vector4 PlacementOffset { get; set; }

    public partial Vector4 ViewportLinear { get; set; }

    public partial Vector4 ViewportBounds { get; set; }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Records;
        public ShaderReferenceSlot Bindings;
        public uint FirstRecord;
        public uint RecordCount;
        public Vector2 TargetSize;
        public Vector2 PixelOrigin;
        public uint Reserved0;
        public uint Reserved1;
        public Vector4 PlacementLinear;
        public Vector4 PlacementOffset;
        public Vector4 ViewportLinear;
        public Vector4 ViewportBounds;
    }
}

internal partial record struct DistanceFieldRectangleBatch2D : IShaderArguments
{
    private TransferData _data;

    internal DistanceFieldRectangleBatch2D(IGpuRef<DistanceFieldRectangleRange2D> placements, uint firstPlacement, uint placementCount, uint recordCount)
    {
        Placements = placements;
        _data = new() { FirstPlacement = firstPlacement, PlacementCount = placementCount, RecordCount = recordCount };
    }

    public IGpuRef<DistanceFieldRectangleRange2D> Placements { get; set; }

    public partial uint FirstPlacement { get; set; }

    public partial uint PlacementCount { get; set; }

    public partial uint RecordCount { get; set; }

    public partial uint Reserved { get; set; }

    static string IShaderArguments.RootParameter => "batchArguments";

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Placements;
        public uint FirstPlacement;
        public uint PlacementCount;
        public uint RecordCount;
        public uint Reserved;
    }
}
