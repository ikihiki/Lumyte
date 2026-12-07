using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal partial record struct StrokeStripArguments2D : IShaderArguments
{
    private TransferData _data;

    /// <summary>Initializes a new instance of the <see cref="StrokeStripArguments2D"/> structure.</summary>
    public StrokeStripArguments2D(IGpuRef<Vector4> data, Vector2 size, uint tuning, uint first = 0)
    {
        _data = new()
        {
            Size = size,
            Tuning = tuning,
            First = first,
        };

        Data = data;
    }

    /// <summary>Gets or sets the shader Data value.</summary>
    public IGpuRef<Vector4> Data { get; set; }

    /// <summary>Gets or sets the shader Size value.</summary>
    public partial Vector2 Size { get; set; }

    public partial uint Tuning { get; set; }

    public partial uint First { get; set; }

    // This declaration is the wire ABI. Keep shader declarations in exactly this order.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct TransferData
    {
        public ShaderReferenceSlot Data;
        public Vector2 Size;
        public uint Tuning;
        public uint First;
    }
}
