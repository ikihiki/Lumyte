using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal partial record struct DrawPacketBatchArguments2D : IShaderArguments
{
    private TransferData _data;

    internal DrawPacketBatchArguments2D(IGpuRef<DrawRangeArguments2D<DrawImageMetadata2D>> placements, uint firstPlacement, uint placementCount, uint recordCount)
    {
        Placements = placements;
        _data = new() { FirstPlacement = firstPlacement, PlacementCount = placementCount, RecordCount = recordCount };
    }

    public IGpuRef<DrawRangeArguments2D<DrawImageMetadata2D>> Placements { get; set; }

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
