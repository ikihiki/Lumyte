using System.Numerics;
using System.Runtime.InteropServices;

namespace Lumyte.Graphics.Tests;

/// <summary>Tests the explicit, optional reflection boundary independently of transfer serialization.</summary>
public sealed partial class ShaderTransferDiagnosticBoundaryTests
{
    [StructLayout(LayoutKind.Explicit, Size = 32)]
    private struct Outer
    {
        [FieldOffset(8)]
        public Inner Nested;
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct Inner
    {
        [FieldOffset(4)]
        public Vector3 Position;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WithBoolean
    {
        public bool Enabled;
        public int Value;
    }
}
